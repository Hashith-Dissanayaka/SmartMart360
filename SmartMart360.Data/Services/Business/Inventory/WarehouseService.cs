using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Inventory;
using SmartMart360.Core.Services.Business.Inventory;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Services.Business.Inventory
{
    public class WarehouseService
    {
        private static void CheckAccess(User user, MySqlConnection connection, MySqlTransaction transaction)
        {
            if (user == null || !user.IsActive || user.UserId <= 0 || !WarehouseRules.CanAccess(user.Role))
                throw new InvalidOperationException("Warehouse access is restricted to Manager and Stock Keeper.");
            using var command = new MySqlCommand("SELECT role,is_active FROM users WHERE user_id=@id", connection, transaction);
            command.Parameters.AddWithValue("@id", user.UserId);
            using var reader = command.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean("is_active") || reader.GetString("role") != user.Role || !WarehouseRules.CanAccess(reader.GetString("role")))
                throw new InvalidOperationException("Your account permissions changed. Sign in again.");
        }

        // One consistent read-only snapshot. No stock writes, no new transactions recorded.
        public WarehouseSnapshot Load(User user, bool includeMovements)
        {
            using var connection = DatabaseConnection.GetConnection();
            connection.Open();
            using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);
            CheckAccess(user, connection, transaction);
            var snapshot = new WarehouseSnapshot();
            using (var command = new MySqlCommand("SELECT CURRENT_DATE()", connection, transaction))
                snapshot.AsOfDate = Convert.ToDateTime(command.ExecuteScalar()).Date;
            var products = new Dictionary<int, WarehouseProduct>();
            using (var command = new MySqlCommand(@"SELECT p.product_id,p.product_name,p.barcode,p.is_active,p.minimum_stock_level,u.unit_symbol
                FROM products p JOIN units u ON u.unit_id=p.base_unit_id
                ORDER BY p.product_name,p.product_id", connection, transaction))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var product = new WarehouseProduct
                    {
                        ProductId = reader.GetInt32("product_id"),
                        ProductName = reader.GetString("product_name"),
                        Barcode = reader.GetString("barcode"),
                        Unit = reader.GetString("unit_symbol"),
                        IsActive = reader.GetBoolean("is_active"),
                        Minimum = reader.GetDecimal("minimum_stock_level")
                    };
                    products.Add(product.ProductId, product);
                    snapshot.Products.Add(product);
                }
            }
            using (var command = new MySqlCommand(@"SELECT b.batch_id,b.product_id,b.supplier_batch_number,b.expiry_date,b.received_date,b.initial_quantity,
                w.quantity, COALESCE((SELECT e.action_type='Recall' FROM stock_control_events e WHERE e.batch_id=b.batch_id AND e.action_type IN ('Recall','Release recall') ORDER BY e.event_id DESC LIMIT 1),0) AS is_recalled, COALESCE((SELECT MAX(e.event_id) FROM stock_control_events e WHERE e.batch_id=b.batch_id),0) AS last_event_id,p.product_name,p.barcode,p.tracks_expiry,p.is_active,u.unit_symbol,g.grn_number,po.supplier_name_snapshot
                FROM stock_batches b JOIN warehouse_stock w ON w.batch_id=b.batch_id
                JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id
                JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id
                JOIN purchase_orders po ON po.purchase_order_id=g.purchase_order_id
                WHERE g.status='Completed' ORDER BY p.product_name,b.expiry_date IS NULL,b.expiry_date,b.batch_id", connection, transaction))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var batch = new WarehouseBatch
                    {
                        BatchId = reader.GetInt32("batch_id"),
                        ProductId = reader.GetInt32("product_id"),
                        ProductName = reader.GetString("product_name"),
                        Barcode = reader.GetString("barcode"),
                        Unit = reader.GetString("unit_symbol"),
                        SupplierBatch = reader.IsDBNull(reader.GetOrdinal("supplier_batch_number")) ? "—" : reader.GetString("supplier_batch_number"),
                        GrnNumber = reader.GetString("grn_number"),
                        Supplier = reader.GetString("supplier_name_snapshot"),
                        ReceivedDate = reader.GetDateTime("received_date"),
                        InitialQuantity = reader.GetDecimal("initial_quantity"),
                        Quantity = reader.GetDecimal("quantity"),
                        IsRecalled = reader.GetBoolean("is_recalled"),
                        LastControlEventId = reader.GetInt32("last_event_id"),
                        TracksExpiry = reader.GetBoolean("tracks_expiry"),
                        IsActive = reader.GetBoolean("is_active"),
                        ExpiryDate = reader.IsDBNull(reader.GetOrdinal("expiry_date")) ? null : reader.GetDateTime("expiry_date")
                    };
                    batch.ExpiryStatus = WarehouseRules.ExpiryStatus(batch.TracksExpiry, batch.ExpiryDate, snapshot.AsOfDate);
                    if (batch.ExpiryDate.HasValue) batch.DaysRemaining = (batch.ExpiryDate.Value.Date - snapshot.AsOfDate).Days;
                    snapshot.Batches.Add(batch);
                    var product = products[batch.ProductId];
                    product.Quantity += batch.Quantity;
                    if (!batch.IsRestricted && batch.IsActive) product.InDateQuantity += batch.Quantity;
                    if (batch.Quantity > 0) product.BatchCount++;
                }
            }
            foreach (var product in snapshot.Products)
                product.Status = WarehouseRules.StockStatus(product.IsActive, product.Quantity, product.InDateQuantity, product.Minimum);

            using (var command = new MySqlCommand(@"SELECT e.event_id,e.batch_id,e.action_type,e.quantity_before,e.quantity_after,e.reason,e.created_at,u.full_name
                FROM stock_control_events e JOIN users u ON u.user_id=e.created_by ORDER BY e.event_id DESC", connection, transaction))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read()) snapshot.ControlEvents.Add(new StockControlEvent
                {
                    EventId = reader.GetInt32("event_id"),
                    BatchId = reader.GetInt32("batch_id"),
                    Action = reader.GetString("action_type"),
                    Before = reader.GetDecimal("quantity_before"),
                    After = reader.GetDecimal("quantity_after"),
                    Reason = reader.GetString("reason"),
                    RecordedBy = reader.GetString("full_name"),
                    CreatedAt = reader.GetDateTime("created_at")
                });
            }

            if (includeMovements)
            {
                using var command = new MySqlCommand(@"SELECT m.movement_id,m.batch_id,m.movement_type,m.quantity,m.reference_type,m.reference_id,m.created_at,
                    p.product_name,p.barcode,u.unit_symbol,usr.full_name,COALESCE(g.grn_number,'') grn_number
                    FROM stock_movements m JOIN stock_batches b ON b.batch_id=m.batch_id
                    JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id
                    JOIN users usr ON usr.user_id=m.created_by
                    LEFT JOIN goods_received_notes g ON m.reference_type='GRN' AND g.grn_id=m.reference_id
                    ORDER BY m.created_at DESC,m.movement_id DESC", connection, transaction);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    string grn = reader.GetString("grn_number");
                    snapshot.Movements.Add(new WarehouseMovement
                    {
                        MovementId = reader.GetInt64("movement_id"),
                        BatchId = reader.GetInt32("batch_id"),
                        ProductName = reader.GetString("product_name"),
                        Barcode = reader.GetString("barcode"),
                        Unit = reader.GetString("unit_symbol"),
                        MovementType = reader.GetString("movement_type"),
                        Quantity = reader.GetDecimal("quantity"),
                        Reference = grn.Length > 0 ? grn : reader.GetString("reference_type") + " #" + reader.GetInt32("reference_id"),
                        RecordedBy = reader.GetString("full_name"),
                        CreatedAt = reader.GetDateTime("created_at")
                    });
                }
            }
            transaction.Commit();
            return snapshot;
        }
    }
}
