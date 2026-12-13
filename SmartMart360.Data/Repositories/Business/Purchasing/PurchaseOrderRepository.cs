using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Data.Repositories.Business.Purchasing
{
    // Internal operations: the UI must call PurchaseOrderService.
    public class PurchaseOrderRepository
    {
        private const string HeaderColumns = @"po.purchase_order_id, po.po_number, po.supplier_id, po.supplier_name_snapshot,
            po.order_date, po.expected_delivery_date, po.credit_days, po.default_credit_days_snapshot, po.credit_terms_change_reason, po.status,
            po.order_total, po.notes, po.created_by, po.confirmed_by,
            po.confirmed_at, po.cancelled_by, po.cancelled_at, po.cancellation_reason,
            po.closed_by, po.closed_at, po.closure_reason, po.created_at,
            po.updated_at";
        private const string ItemColumns = @"purchase_order_item_id, purchase_order_id, product_id, purchase_unit_id,
            product_name_snapshot, barcode_snapshot, purchase_unit_snapshot, base_unit_snapshot,
            purchase_allows_decimal, base_allows_decimal, conversion_factor, ordered_quantity,
            ordered_base_quantity, reference_purchase_cost, order_purchase_cost, line_total, price_change_reason";

        private string? ReadOptionalString(MySqlDataReader reader, string column)
        {
            if (reader.IsDBNull(reader.GetOrdinal(column))) return null;
            return reader.GetString(column);
        }

        private int? ReadOptionalInt32(MySqlDataReader reader, string column)
        {
            if (reader.IsDBNull(reader.GetOrdinal(column))) return null;
            return reader.GetInt32(column);
        }

        private DateTime? ReadOptionalDateTime(MySqlDataReader reader, string column)
        {
            if (reader.IsDBNull(reader.GetOrdinal(column))) return null;
            return reader.GetDateTime(column);
        }

        private PurchaseOrder ReadOrder(MySqlDataReader reader)
        {
            PurchaseOrder value = new PurchaseOrder();
            value.PurchaseOrderId = reader.GetInt32("purchase_order_id");
            value.PoNumber = reader.GetString("po_number");
            value.SupplierId = reader.GetInt32("supplier_id");
            value.SupplierNameSnapshot = reader.GetString("supplier_name_snapshot");
            value.OrderDate = reader.GetDateTime("order_date");
            value.ExpectedDeliveryDate = ReadOptionalDateTime(reader, "expected_delivery_date");
            value.CreditDays = reader.GetInt32("credit_days");
            value.DefaultCreditDaysSnapshot = ReadOptionalInt32(reader, "default_credit_days_snapshot");
            value.CreditTermsChangeReason = ReadOptionalString(reader, "credit_terms_change_reason");
            value.Status = PurchaseOrderStatusText.FromDatabaseValue(reader.GetString("status"));
            value.OrderTotal = reader.GetDecimal("order_total");
            value.Notes = ReadOptionalString(reader, "notes");
            value.CreatedBy = reader.GetInt32("created_by");
            value.ConfirmedBy = ReadOptionalInt32(reader, "confirmed_by");
            value.ConfirmedAt = ReadOptionalDateTime(reader, "confirmed_at");
            value.CancelledBy = ReadOptionalInt32(reader, "cancelled_by");
            value.CancelledAt = ReadOptionalDateTime(reader, "cancelled_at");
            value.CancellationReason = ReadOptionalString(reader, "cancellation_reason");
            value.ClosedBy = ReadOptionalInt32(reader, "closed_by");
            value.ClosedAt = ReadOptionalDateTime(reader, "closed_at");
            value.ClosureReason = ReadOptionalString(reader, "closure_reason");
            value.CreatedAt = reader.GetDateTime("created_at");
            value.UpdatedAt = reader.GetDateTime("updated_at");
            return value;
        }

        private PurchaseOrderItem ReadItem(MySqlDataReader reader)
        {
            PurchaseOrderItem value = new PurchaseOrderItem();
            value.PurchaseOrderItemId = reader.GetInt32("purchase_order_item_id");
            value.PurchaseOrderId = reader.GetInt32("purchase_order_id");
            value.ProductId = reader.GetInt32("product_id");
            value.PurchaseUnitId = reader.GetInt32("purchase_unit_id");
            value.ProductNameSnapshot = reader.GetString("product_name_snapshot");
            value.BarcodeSnapshot = reader.GetString("barcode_snapshot");
            value.PurchaseUnitSnapshot = reader.GetString("purchase_unit_snapshot");
            value.BaseUnitSnapshot = reader.GetString("base_unit_snapshot");
            value.PurchaseAllowsDecimal = reader.GetBoolean("purchase_allows_decimal");
            value.BaseAllowsDecimal = reader.GetBoolean("base_allows_decimal");
            value.ConversionFactor = reader.GetDecimal("conversion_factor");
            value.OrderedQuantity = reader.GetDecimal("ordered_quantity");
            value.OrderedBaseQuantity = reader.GetDecimal("ordered_base_quantity");
            value.ReferencePurchaseCost = reader.GetDecimal("reference_purchase_cost");
            value.OrderPurchaseCost = reader.GetDecimal("order_purchase_cost");
            value.PriceChangeReason = ReadOptionalString(reader, "price_change_reason");
            value.LineTotal = reader.GetDecimal("line_total");
            return value;
        }

        // List results contain headers only. Open the details to load items.
        internal List<PurchaseOrder> GetOrders(string search, PurchaseOrderStatus? status,
            int? supplierId, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = "SELECT " + HeaderColumns + @" FROM purchase_orders po
                WHERE (@search = '' OR LOCATE(@search, po.po_number) > 0
                    OR LOCATE(@search, po.supplier_name_snapshot) > 0
                    OR EXISTS (SELECT 1 FROM purchase_order_items poi
                        WHERE poi.purchase_order_id = po.purchase_order_id
                        AND (LOCATE(@search, poi.product_name_snapshot) > 0
                        OR LOCATE(@search, poi.barcode_snapshot) > 0)))";
            if (status.HasValue) query += " AND po.status = @status";
            if (supplierId.HasValue) query += " AND po.supplier_id = @supplier";
            query += " ORDER BY po.order_date DESC, po.purchase_order_id DESC";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@search", search);
            if (status.HasValue)
                cmd.Parameters.AddWithValue("@status", PurchaseOrderStatusText.ToDatabaseValue(status.Value));
            if (supplierId.HasValue) cmd.Parameters.AddWithValue("@supplier", supplierId.Value);
            using MySqlDataReader reader = cmd.ExecuteReader();
            List<PurchaseOrder> orders = new List<PurchaseOrder>();
            while (reader.Read()) orders.Add(ReadOrder(reader));
            return orders;
        }

        internal PurchaseOrder? GetOrder(int id, bool lockRows,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = "SELECT " + HeaderColumns + " FROM purchase_orders po WHERE po.purchase_order_id = @id";
            if (lockRows) query += " FOR UPDATE";
            PurchaseOrder order;
            using (MySqlCommand cmd = new MySqlCommand(query, con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", id);
                using MySqlDataReader reader = cmd.ExecuteReader();
                if (!reader.Read()) return null;
                order = ReadOrder(reader);
            }
            query = "SELECT " + ItemColumns + " FROM purchase_order_items WHERE purchase_order_id = @id ORDER BY purchase_order_item_id";
            if (lockRows) query += " FOR UPDATE";
            using (MySqlCommand cmd = new MySqlCommand(query, con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", id);
                using MySqlDataReader reader = cmd.ExecuteReader();
                while (reader.Read()) order.Items.Add(ReadItem(reader));
            }
            // Read after locking the parent row on writes. All writers lock the same parent.
            using (MySqlCommand cmd = new MySqlCommand(
                "SELECT COALESCE(MAX(status_history_id), 0) FROM purchase_order_status_history WHERE purchase_order_id = @id", con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", id);
                order.LatestStatusHistoryId = Convert.ToInt64(cmd.ExecuteScalar());
            }
            return order;
        }

        // Use PurchaseOrderItem as a lookup template to avoid duplicate model classes.
        // The join verifies the purchase configuration belongs to the product.
        private const string ConfigurationQuery = @"SELECT p.product_id, p.product_name,
            p.barcode, pu.purchase_unit_id, pu.base_quantity, pu.reference_purchase_cost,
            u.unit_name AS purchase_unit_name, b.unit_name AS base_unit_name,
            u.allows_decimal AS purchase_decimal, b.allows_decimal AS base_decimal
            FROM product_purchase_units pu
            INNER JOIN products p ON p.product_id = pu.product_id
            INNER JOIN units u ON u.unit_id = pu.unit_id
            INNER JOIN units b ON b.unit_id = p.base_unit_id
            WHERE p.is_active = TRUE AND pu.is_active = TRUE
                AND u.is_active = TRUE AND b.is_active = TRUE";

        private PurchaseOrderItem ReadConfiguration(MySqlDataReader reader)
        {
            PurchaseOrderItem item = new PurchaseOrderItem();
            item.ProductId = reader.GetInt32("product_id");
            item.PurchaseUnitId = reader.GetInt32("purchase_unit_id");
            item.ProductNameSnapshot = reader.GetString("product_name");
            item.BarcodeSnapshot = reader.GetString("barcode");
            item.PurchaseUnitSnapshot = reader.GetString("purchase_unit_name");
            item.BaseUnitSnapshot = reader.GetString("base_unit_name");
            item.PurchaseAllowsDecimal = reader.GetBoolean("purchase_decimal");
            item.BaseAllowsDecimal = reader.GetBoolean("base_decimal");
            item.ConversionFactor = reader.GetDecimal("base_quantity");
            item.ReferencePurchaseCost = reader.GetDecimal("reference_purchase_cost");
            item.OrderPurchaseCost = item.ReferencePurchaseCost;
            return item;
        }

        internal List<PurchaseOrderItem> GetAvailableConfigurations(string search, int? productId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = ConfigurationQuery + @" AND (@search = ''
                OR LOCATE(@search, p.product_name) > 0 OR LOCATE(@search, p.barcode) > 0)";
            if (productId.HasValue) query += " AND p.product_id = @product";
            query += " ORDER BY p.product_name, p.product_id, pu.base_quantity, pu.purchase_unit_id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@search", search);
            if (productId.HasValue) cmd.Parameters.AddWithValue("@product", productId.Value);
            using MySqlDataReader reader = cmd.ExecuteReader();
            List<PurchaseOrderItem> items = new List<PurchaseOrderItem>();
            while (reader.Read()) items.Add(ReadConfiguration(reader));
            return items;
        }

        internal PurchaseOrderItem? GetActiveConfiguration(int productId, int configurationId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = ConfigurationQuery + " AND p.product_id = @product AND pu.purchase_unit_id = @config FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@product", productId);
            cmd.Parameters.AddWithValue("@config", configurationId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            return ReadConfiguration(reader);
        }

        private void AddHeaderParameters(MySqlCommand cmd, PurchaseOrder order)
        {
            cmd.Parameters.AddWithValue("@supplier", order.SupplierId);
            cmd.Parameters.AddWithValue("@supplierName", order.SupplierNameSnapshot);
            cmd.Parameters.AddWithValue("@delivery", (object?)order.ExpectedDeliveryDate ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@credit", order.CreditDays);
            cmd.Parameters.AddWithValue("@defaultCredit", (object?)order.DefaultCreditDaysSnapshot ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@creditReason", (object?)order.CreditTermsChangeReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@total", order.OrderTotal);
            cmd.Parameters.AddWithValue("@notes", (object?)order.Notes ?? DBNull.Value);
        }

        internal int InsertDraft(PurchaseOrder order, MySqlConnection con, MySqlTransaction transaction)
        {
            // The temporary number is never committed; the auto-increment ID gives a unique final number.
            string query = @"INSERT INTO purchase_orders (po_number, supplier_id, supplier_name_snapshot,
                order_date, expected_delivery_date, credit_days, default_credit_days_snapshot, credit_terms_change_reason, status, order_total, notes, created_by)
                VALUES (@number, @supplier, @supplierName, @orderDate, @delivery, @credit, @defaultCredit, @creditReason, 'Draft', @total, @notes, @creator)";
            int id;
            using (MySqlCommand cmd = new MySqlCommand(query, con, transaction))
            {
                AddHeaderParameters(cmd, order);
                cmd.Parameters.AddWithValue("@number", "TMP-" + Guid.NewGuid().ToString("N").Substring(0, 26));
                cmd.Parameters.AddWithValue("@orderDate", order.OrderDate);
                cmd.Parameters.AddWithValue("@creator", order.CreatedBy);
                cmd.ExecuteNonQuery();
                id = checked((int)cmd.LastInsertedId);
            }
            using (MySqlCommand cmd = new MySqlCommand("UPDATE purchase_orders SET po_number = @number WHERE purchase_order_id = @id", con, transaction))
            {
                cmd.Parameters.AddWithValue("@number", "PO-" + order.OrderDate.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture) + "-" + id.ToString("D8", System.Globalization.CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
            }
            return id;
        }

        internal void UpdateDraft(PurchaseOrder order, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE purchase_orders SET supplier_id = @supplier,
                supplier_name_snapshot = @supplierName, expected_delivery_date = @delivery,
                credit_days = @credit, default_credit_days_snapshot = @defaultCredit, credit_terms_change_reason = @creditReason, order_total = @total, notes = @notes
                WHERE purchase_order_id = @id AND status IN ('Draft', 'Returned')";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            AddHeaderParameters(cmd, order);
            cmd.Parameters.AddWithValue("@id", order.PurchaseOrderId);
            cmd.ExecuteNonQuery();
        }

        internal void ReplaceDraftItems(PurchaseOrder order, MySqlConnection con, MySqlTransaction transaction)
        {
            // The service already holds the parent row lock and has verified Draft status.
            using (MySqlCommand cmd = new MySqlCommand("DELETE FROM purchase_order_items WHERE purchase_order_id = @id", con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", order.PurchaseOrderId);
                cmd.ExecuteNonQuery();
            }
            string query = @"INSERT INTO purchase_order_items (
                purchase_order_id, product_id, purchase_unit_id, product_name_snapshot,
                barcode_snapshot, purchase_unit_snapshot, base_unit_snapshot, purchase_allows_decimal,
                base_allows_decimal, conversion_factor, ordered_quantity, ordered_base_quantity,
                reference_purchase_cost, order_purchase_cost, line_total, price_change_reason)
                VALUES (@purchase_order_id, @product_id, @purchase_unit_id, @product_name_snapshot,
                @barcode_snapshot, @purchase_unit_snapshot, @base_unit_snapshot, @purchase_allows_decimal,
                @base_allows_decimal, @conversion_factor, @ordered_quantity, @ordered_base_quantity,
                @reference_purchase_cost, @order_purchase_cost, @line_total, @priceReason)";
            foreach (PurchaseOrderItem item in order.Items)
            {
                using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
                cmd.Parameters.AddWithValue("@purchase_order_id", order.PurchaseOrderId);
                cmd.Parameters.AddWithValue("@product_id", item.ProductId);
                cmd.Parameters.AddWithValue("@purchase_unit_id", item.PurchaseUnitId);
                cmd.Parameters.AddWithValue("@product_name_snapshot", item.ProductNameSnapshot);
                cmd.Parameters.AddWithValue("@barcode_snapshot", item.BarcodeSnapshot);
                cmd.Parameters.AddWithValue("@purchase_unit_snapshot", item.PurchaseUnitSnapshot);
                cmd.Parameters.AddWithValue("@base_unit_snapshot", item.BaseUnitSnapshot);
                cmd.Parameters.AddWithValue("@purchase_allows_decimal", item.PurchaseAllowsDecimal);
                cmd.Parameters.AddWithValue("@base_allows_decimal", item.BaseAllowsDecimal);
                cmd.Parameters.AddWithValue("@conversion_factor", item.ConversionFactor);
                cmd.Parameters.AddWithValue("@ordered_quantity", item.OrderedQuantity);
                cmd.Parameters.AddWithValue("@ordered_base_quantity", item.OrderedBaseQuantity);
                cmd.Parameters.AddWithValue("@reference_purchase_cost", item.ReferencePurchaseCost);
                cmd.Parameters.AddWithValue("@order_purchase_cost", item.OrderPurchaseCost);
                cmd.Parameters.AddWithValue("@line_total", item.LineTotal);
                cmd.Parameters.AddWithValue("@priceReason", (object?)item.PriceChangeReason ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }

        internal void ConfirmOrder(int id, int userId, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE purchase_orders SET status = 'Ordered', confirmed_by = @user,
                confirmed_at = CURRENT_TIMESTAMP WHERE purchase_order_id = @id AND status IN ('Draft', 'Pending Approval')";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@user", userId);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Order is no longer a draft.");
        }

        internal void CancelOrder(int id, int userId, string reason, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE purchase_orders SET status = 'Cancelled', cancelled_by = @user,
                cancelled_at = CURRENT_TIMESTAMP, cancellation_reason = @reason
                WHERE purchase_order_id = @id AND status IN ('Draft', 'Returned', 'Pending Approval', 'Ordered')";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@user", userId);
            cmd.Parameters.AddWithValue("@reason", reason);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Order can no longer be cancelled.");
        }

        internal void ChangeApprovalStatus(int id, PurchaseOrderStatus previous, PurchaseOrderStatus target,
            MySqlConnection con, MySqlTransaction transaction)
        {
            const string query = "UPDATE purchase_orders SET status = @target WHERE purchase_order_id = @id AND status = @previous";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@target", PurchaseOrderStatusText.ToDatabaseValue(target));
            cmd.Parameters.AddWithValue("@previous", PurchaseOrderStatusText.ToDatabaseValue(previous));
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Order status has changed. Refresh and try again.");
        }

        internal void AddHistory(int id, string eventType, PurchaseOrderStatus? previous, PurchaseOrderStatus target,
            int userId, string? reason, MySqlConnection con, MySqlTransaction transaction)
        {
            // Actor name and role come from the database, never from editable UI text.
            const string query = @"INSERT INTO purchase_order_status_history
                (purchase_order_id, event_type, previous_status, new_status, changed_by,
                changed_by_name_snapshot, changed_by_role_snapshot, reason)
                SELECT @id, @event, @previous, @target, user_id, full_name, role, @reason
                FROM users WHERE user_id = @user AND is_active = TRUE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@event", eventType);
            object previousValue = DBNull.Value;
            if (previous.HasValue) previousValue = PurchaseOrderStatusText.ToDatabaseValue(previous.Value);
            cmd.Parameters.AddWithValue("@previous", previousValue);
            cmd.Parameters.AddWithValue("@target", PurchaseOrderStatusText.ToDatabaseValue(target));
            cmd.Parameters.AddWithValue("@user", userId);
            cmd.Parameters.AddWithValue("@reason", (object?)reason ?? DBNull.Value);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Cannot record purchase order audit history.");
        }

        internal List<PurchaseOrderStatusHistory> GetHistory(int id, MySqlConnection con, MySqlTransaction transaction)
        {
            const string query = @"SELECT status_history_id, purchase_order_id, event_type, previous_status,
                new_status, changed_by, changed_by_name_snapshot, changed_by_role_snapshot, changed_at, reason
                FROM purchase_order_status_history WHERE purchase_order_id = @id ORDER BY status_history_id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            using MySqlDataReader reader = cmd.ExecuteReader();
            List<PurchaseOrderStatusHistory> result = new List<PurchaseOrderStatusHistory>();
            while (reader.Read())
            {
                PurchaseOrderStatusHistory history = new PurchaseOrderStatusHistory();
                history.StatusHistoryId = reader.GetInt64("status_history_id");
                history.PurchaseOrderId = reader.GetInt32("purchase_order_id");
                history.EventType = reader.GetString("event_type");
                string? previous = ReadOptionalString(reader, "previous_status");
                if (previous != null) history.PreviousStatus = PurchaseOrderStatusText.FromDatabaseValue(previous);
                history.NewStatus = PurchaseOrderStatusText.FromDatabaseValue(reader.GetString("new_status"));
                history.ChangedBy = ReadOptionalInt32(reader, "changed_by");
                history.ChangedByNameSnapshot = ReadOptionalString(reader, "changed_by_name_snapshot");
                history.ChangedByRoleSnapshot = ReadOptionalString(reader, "changed_by_role_snapshot");
                history.ChangedAt = reader.GetDateTime("changed_at");
                history.Reason = ReadOptionalString(reader, "reason");
                result.Add(history);
            }
            return result;
        }
    }
}
