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
    public class SmartRackService
    {
        private static MySqlCommand Cmd(MySqlConnection c, MySqlTransaction t, string sql, params (string Name, object Value)[] args)
        {
            var cmd = new MySqlCommand(sql, c, t);
            foreach (var arg in args) cmd.Parameters.AddWithValue(arg.Name, arg.Value);
            return cmd;
        }
        private static void Access(User user, MySqlConnection c, MySqlTransaction t, bool manager, bool write)
        {
            if (user == null || !user.IsActive || !SmartRackRules.CanAccess(user.Role) || (manager && !SmartRackRules.CanConfigure(user.Role)))
                throw new InvalidOperationException("Access denied.");
            using var cmd = Cmd(c, t, "SELECT role,is_active FROM users WHERE user_id=@id" + (write ? " FOR UPDATE" : ""), ("@id", user.UserId));
            using var r = cmd.ExecuteReader();
            if (!r.Read() || !r.GetBoolean("is_active") || r.GetString("role") != user.Role) throw new InvalidOperationException("Permissions changed. Sign in again.");
        }
        private static DateTime Today(MySqlConnection c, MySqlTransaction t)
        {
            using var cmd = Cmd(c, t, "SELECT CURRENT_DATE()");
            return Convert.ToDateTime(cmd.ExecuteScalar()).Date;
        }
        public RackSnapshot Load(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open();
            using var t = c.BeginTransaction(IsolationLevel.RepeatableRead);
            Access(user, c, t, false, false);
            var result = new RackSnapshot(); DateTime today = Today(c, t);
            using (var cmd = Cmd(c, t, @"SELECT p.product_id,p.product_name,(p.is_active AND u.is_active) is_active,u.unit_symbol,u.allows_decimal FROM products p JOIN units u ON u.unit_id=p.base_unit_id ORDER BY p.product_name"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) result.Products.Add(new RackProduct { ProductId = r.GetInt32("product_id"), Name = r.GetString("product_name"), Active = r.GetBoolean("is_active"), Unit = r.GetString("unit_symbol"), AllowsDecimal = r.GetBoolean("allows_decimal") });
            var byId = new Dictionary<int, SmartRack>();
            using (var cmd = Cmd(c, t, @"SELECT r.*,p.product_name,(p.is_active AND u.is_active) product_active,u.unit_symbol,u.allows_decimal FROM smart_racks r JOIN products p ON p.product_id=r.product_id JOIN units u ON u.unit_id=p.base_unit_id ORDER BY r.rack_code"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) { var rack = ReadRack(r); result.Racks.Add(rack); byId.Add(rack.RackId, rack); }
            using (var cmd = Cmd(c, t, @"SELECT s.rack_id,s.quantity,b.batch_id,b.supplier_batch_number,b.expiry_date,p.tracks_expiry,(p.is_active AND u.is_active) product_active,COALESCE((SELECT e.action_type='Recall' FROM stock_control_events e WHERE e.batch_id=b.batch_id AND e.action_type IN ('Recall','Release recall') ORDER BY e.event_id DESC LIMIT 1),0) is_recalled FROM rack_stock s JOIN stock_batches b ON b.batch_id=s.batch_id JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id WHERE s.quantity>0 ORDER BY b.expiry_date IS NULL,b.expiry_date,b.batch_id"))
            using (var r = cmd.ExecuteReader()) while (r.Read())
            {
                var b = new RackBatch { RackId = r.GetInt32("rack_id"), BatchId = r.GetInt32("batch_id"), Quantity = r.GetDecimal("quantity"), SupplierBatch = r.IsDBNull(r.GetOrdinal("supplier_batch_number")) ? "—" : r.GetString("supplier_batch_number"), Expiry = r.IsDBNull(r.GetOrdinal("expiry_date")) ? null : r.GetDateTime("expiry_date") };
                bool recalled = r.GetBoolean("is_recalled");
                bool active = r.GetBoolean("product_active");
                b.Status = recalled ? "Recalled" : !active ? "Product inactive" : WarehouseRules.ExpiryStatus(r.GetBoolean("tracks_expiry"), b.Expiry, today);
                var rack = byId[b.RackId]; rack.Quantity += b.Quantity;
                if (!recalled && active && !WarehouseRules.IsRestricted(r.GetBoolean("tracks_expiry"), b.Expiry, today)) rack.Usable += b.Quantity;
                result.Batches.Add(b);
            }
            var available = new Dictionary<int, decimal>();
            using (var cmd = Cmd(c, t, @"SELECT b.product_id,SUM(w.quantity) qty FROM warehouse_stock w JOIN stock_batches b ON b.batch_id=w.batch_id JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id WHERE p.is_active=1 AND u.is_active=1 AND g.status='Completed' AND (b.expiry_date>CURRENT_DATE() OR (b.expiry_date IS NULL AND p.tracks_expiry=0)) AND COALESCE((SELECT e.action_type='Recall' FROM stock_control_events e WHERE e.batch_id=b.batch_id AND e.action_type IN ('Recall','Release recall') ORDER BY e.event_id DESC LIMIT 1),0)=0 GROUP BY b.product_id"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) available[r.GetInt32("product_id")] = r.GetDecimal("qty");
            var physical = new Dictionary<int, decimal>();
            using (var cmd = Cmd(c, t, @"SELECT b.product_id,SUM(w.quantity) qty FROM warehouse_stock w JOIN stock_batches b ON b.batch_id=w.batch_id GROUP BY b.product_id"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) physical[r.GetInt32("product_id")] = r.GetDecimal("qty");
            var assigned = new Dictionary<int, int>();
            foreach (var item in result.Racks) assigned[item.ProductId] = assigned.TryGetValue(item.ProductId, out int n) ? n + 1 : 1;
            foreach (var product in result.Products)
            {
                product.WarehouseUsable = available.TryGetValue(product.ProductId, out decimal usable) ? usable : 0;
                product.WarehousePhysical = physical.TryGetValue(product.ProductId, out decimal stock) ? stock : 0;
                product.AssignedRacks = assigned.TryGetValue(product.ProductId, out int count) ? count : 0;
            }
            foreach (var rack in result.Racks) { rack.WarehouseUsable = available.TryGetValue(rack.ProductId, out decimal q) ? q : 0; rack.Status = SmartRackRules.Status(rack.Active, rack.ProductActive, rack.Quantity, rack.Usable, rack.RefillLevel); }
            using (var cmd = Cmd(c, t, @"SELECT tr.*,u.full_name,COALESCE(h.product_label,'Unknown (no movement history)') product_label FROM rack_transfers tr JOIN users u ON u.user_id=tr.created_by LEFT JOIN (SELECT m.reference_id,CASE WHEN COUNT(DISTINCT b.product_id)=1 THEN MAX(CONCAT(p.product_name,' (',un.unit_symbol,')')) ELSE 'Mixed products - verify' END product_label FROM stock_movements m JOIN stock_batches b ON b.batch_id=m.batch_id JOIN products p ON p.product_id=b.product_id JOIN units un ON un.unit_id=p.base_unit_id WHERE m.reference_type='Rack Transfer' GROUP BY m.reference_id) h ON h.reference_id=tr.transfer_id ORDER BY tr.transfer_id DESC"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) result.Transfers.Add(new RackTransfer { RackId = r.GetInt32("rack_id"), TransferId = r.GetInt32("transfer_id"), Direction = r.GetString("direction"), Quantity = r.GetDecimal("quantity"), RecordedBy = r.GetString("full_name"), ProductLabel = r.GetString("product_label"), Date = r.GetDateTime("created_at") });
            t.Commit(); return result;
        }
        private static SmartRack ReadRack(MySqlDataReader r) => new SmartRack { RackId = r.GetInt32("rack_id"), Code = r.GetString("rack_code"), Name = r.GetString("rack_name"), ProductId = r.GetInt32("product_id"), ProductName = r.GetString("product_name"), Unit = r.GetString("unit_symbol"), AllowsDecimal = r.GetBoolean("allows_decimal"), Active = r.GetBoolean("is_active"), ProductActive = r.GetBoolean("product_active"), Capacity = r.GetDecimal("capacity"), RefillLevel = r.GetDecimal("refill_level") };
        private static SmartRack LockRack(MySqlConnection c, MySqlTransaction t, int id)
        {
            using var cmd = Cmd(c, t, @"SELECT r.*,p.product_name,(p.is_active AND u.is_active) product_active,u.unit_symbol,u.allows_decimal FROM smart_racks r JOIN products p ON p.product_id=r.product_id JOIN units u ON u.unit_id=p.base_unit_id WHERE r.rack_id=@id FOR UPDATE", ("@id", id));
            using var r = cmd.ExecuteReader(); if (!r.Read()) throw new InvalidOperationException("Rack not found. Refresh."); return ReadRack(r);
        }
        private static decimal RackQuantity(MySqlConnection c, MySqlTransaction t, int id)
        {
            using var cmd = Cmd(c, t, "SELECT quantity FROM rack_stock WHERE rack_id=@id ORDER BY batch_id FOR UPDATE", ("@id", id));
            using var r = cmd.ExecuteReader(); decimal total = 0; while (r.Read()) total += r.GetDecimal("quantity"); return total;
        }
        public void SaveRack(User user, int id, int productId, string code, string name, decimal capacity, decimal refill, bool active, int? expectedProductId)
        {
            code = (code ?? "").Trim(); name = (name ?? "").Trim();
            if (code.Length == 0 || code.Length > 40 || name.Length == 0 || name.Length > 100) throw new ArgumentException("Enter a rack code (1–40) and name (1–100 characters).");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true, true);
            try
            {
                if (id == 0)
                {
                    bool allows;
                    using (var cmd = Cmd(c, t, @"SELECT p.is_active,u.is_active unit_active,u.allows_decimal FROM products p JOIN units u ON u.unit_id=p.base_unit_id WHERE p.product_id=@id FOR UPDATE", ("@id", productId)))
                    using (var r = cmd.ExecuteReader()) { if (!r.Read() || !r.GetBoolean("is_active") || !r.GetBoolean("unit_active")) throw new ArgumentException("Select an active product and unit."); allows = r.GetBoolean("allows_decimal"); }
                    SmartRackRules.ValidateCapacity(capacity, refill, allows, 0);
                    using var insert = Cmd(c, t, "INSERT INTO smart_racks(rack_code,rack_name,product_id,capacity,refill_level,is_active) VALUES(@code,@name,@p,@cap,@refill,@active)", ("@code", code), ("@name", name), ("@p", productId), ("@cap", capacity), ("@refill", refill), ("@active", active)); insert.ExecuteNonQuery();
                }
                else
                {
                    var rack = LockRack(c, t, id); decimal qty = RackQuantity(c, t, id);
                    if (expectedProductId != rack.ProductId) throw new InvalidOperationException("Rack product changed since opening. Cancel and refresh before editing.");
                    SmartRackRules.ValidateProductChange(rack.ProductId, productId, qty);
                    bool allows = rack.AllowsDecimal;
                    if (productId != rack.ProductId)
                    {
                        using (var cmd = Cmd(c, t, @"SELECT p.is_active,u.is_active unit_active,u.allows_decimal FROM products p JOIN units u ON u.unit_id=p.base_unit_id WHERE p.product_id=@id FOR UPDATE", ("@id", productId)))
                        using (var r = cmd.ExecuteReader()) { if (!r.Read() || !r.GetBoolean("is_active") || !r.GetBoolean("unit_active")) throw new ArgumentException("Select an active product and unit."); allows = r.GetBoolean("allows_decimal"); }
                        // Zero rows from the previous product must not be treated as live inventory.
                        using var clear = Cmd(c, t, "DELETE FROM rack_stock WHERE rack_id=@id AND quantity=0", ("@id", id)); clear.ExecuteNonQuery();
                    }
                    if (!active && qty > 0) throw new ArgumentException("Return all stock before deactivating the rack.");
                    SmartRackRules.ValidateCapacity(capacity, refill, allows, qty);
                    using var update = Cmd(c, t, "UPDATE smart_racks SET rack_code=@code,rack_name=@name,product_id=@p,capacity=@cap,refill_level=@refill,is_active=@active WHERE rack_id=@id", ("@code", code), ("@name", name), ("@p", productId), ("@cap", capacity), ("@refill", refill), ("@active", active), ("@id", id)); update.ExecuteNonQuery();
                }
                t.Commit();
            }
            catch (MySqlException ex) when (ex.Number == 1062) { throw new InvalidOperationException("Rack code already exists.", ex); }
        }
        // All stock writers must lock the rack, product and affected stock rows in a transaction.
        // Future POS must use compatible locks, and consume rack_stock rather than initial_quantity.
        public void Transfer(User user, int rackId, int expectedProductId, decimal quantity, bool toRack, int? returnBatchId = null)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, false, true);
            var rack = LockRack(c, t, rackId); decimal current = RackQuantity(c, t, rackId);
            if (rack.ProductId != expectedProductId) throw new InvalidOperationException("Assigned product changed. Refresh and review the transfer again.");
            if (toRack && returnBatchId.HasValue) throw new ArgumentException("Batch selection is for returns only.");
            if (toRack && (!rack.Active || !rack.ProductActive)) throw new ArgumentException("Inactive racks or products cannot receive stock.");
            // Return is allowed for restricted/expired stock; it stays restricted in warehouse.
            var lots = new List<(int Batch, decimal Quantity)>(); decimal source = 0;
            string sql = toRack ? @"SELECT b.batch_id,w.quantity FROM stock_batches b JOIN warehouse_stock w ON w.batch_id=b.batch_id JOIN products p ON p.product_id=b.product_id JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id WHERE b.product_id=@p AND w.quantity>0 AND g.status='Completed' AND (b.expiry_date>CURRENT_DATE() OR (b.expiry_date IS NULL AND p.tracks_expiry=0)) ORDER BY b.expiry_date IS NULL,b.expiry_date,b.received_date,b.batch_id FOR UPDATE" : @"SELECT b.batch_id,s.quantity FROM rack_stock s JOIN stock_batches b ON b.batch_id=s.batch_id JOIN warehouse_stock w ON w.batch_id=b.batch_id WHERE s.rack_id=@rack AND b.product_id=@p AND s.quantity>0 AND (@batch IS NULL OR b.batch_id=@batch) ORDER BY b.expiry_date IS NULL,b.expiry_date,b.received_date,b.batch_id FOR UPDATE";
            using (var cmd = Cmd(c, t, sql, ("@p", rack.ProductId), ("@rack", rackId), ("@batch", (object?)returnBatchId ?? DBNull.Value)))
            using (var r = cmd.ExecuteReader()) while (r.Read()) { decimal q = r.GetDecimal("quantity"); lots.Add((r.GetInt32("batch_id"), q)); source += q; }
            // The batch and warehouse rows are locked above, just as in StockControlService.
            // Read recall state after obtaining locks, using the current committed state.
            if (toRack)
            {
                var allowed = new List<(int Batch, decimal Quantity)>(); source = 0;
                foreach (var lot in lots)
                {
                    using var check = Cmd(c, t, @"SELECT COALESCE((SELECT action_type='Recall' FROM stock_control_events WHERE batch_id=@b AND action_type IN ('Recall','Release recall') ORDER BY event_id DESC LIMIT 1),0)", ("@b", lot.Batch));
                    if (Convert.ToBoolean(check.ExecuteScalar())) continue;
                    allowed.Add(lot); source += lot.Quantity;
                }
                lots = allowed;
            }
            SmartRackRules.ValidateTransfer(quantity, rack.AllowsDecimal, source, Math.Max(0, rack.Capacity - current), toRack);
            int transferId;
            using (var cmd = Cmd(c, t, "INSERT INTO rack_transfers(rack_id,direction,quantity,created_by) VALUES(@rack,@dir,@qty,@user)", ("@rack", rackId), ("@dir", toRack ? "To Rack" : "To Warehouse"), ("@qty", quantity), ("@user", user.UserId))) { cmd.ExecuteNonQuery(); transferId = checked((int)cmd.LastInsertedId); }
            decimal remaining = quantity;
            foreach (var lot in lots)
            {
                if (remaining == 0) break;
                decimal take = Math.Min(remaining, lot.Quantity);
                using (var cmd = Cmd(c, t, toRack ? "UPDATE warehouse_stock SET quantity=quantity-@q WHERE batch_id=@b AND quantity>=@q" : "UPDATE warehouse_stock SET quantity=quantity+@q WHERE batch_id=@b", ("@q", take), ("@b", lot.Batch)))
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Warehouse balance changed. Retry.");
                using (var cmd = Cmd(c, t, toRack ? "INSERT INTO rack_stock(rack_id,batch_id,quantity) VALUES(@r,@b,@q) ON DUPLICATE KEY UPDATE quantity=quantity+@q" : "UPDATE rack_stock SET quantity=quantity-@q WHERE rack_id=@r AND batch_id=@b AND quantity>=@q", ("@r", rackId), ("@b", lot.Batch), ("@q", take)))
                { int affected = cmd.ExecuteNonQuery(); if (!toRack && affected != 1) throw new InvalidOperationException("Rack balance changed. Retry."); }
                using (var cmd = Cmd(c, t, "INSERT INTO stock_movements(batch_id,movement_type,quantity,reference_type,reference_id,created_by) VALUES(@b,@type,@q,'Rack Transfer',@ref,@u)", ("@b", lot.Batch), ("@type", toRack ? "Rack Transfer Out" : "Rack Return"), ("@q", take), ("@ref", transferId), ("@u", user.UserId))) cmd.ExecuteNonQuery();
                remaining -= take;
            }
            if (remaining != 0) throw new InvalidOperationException("Insufficient stock. Transfer rolled back.");
            t.Commit();
        }
    }
}
