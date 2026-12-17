using System;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Services.Business.Inventory;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Services.Business.Inventory
{
    public class StockControlService
    {
        public void Apply(User user, int batchId, int expectedEvent, decimal expectedQuantity, string action, decimal amount, string reason)
        {
            if (user == null || !user.IsActive || !StockControlRules.CanWrite(user.Role))
                throw new InvalidOperationException("Only a Manager can change warehouse stock or recall batches.");
            using var connection = DatabaseConnection.GetConnection();
            connection.Open();
            using var tx = connection.BeginTransaction(IsolationLevel.ReadCommitted);
            using (var cmd = new MySqlCommand("SELECT role,is_active FROM users WHERE user_id=@id FOR UPDATE", connection, tx))
            {
                cmd.Parameters.AddWithValue("@id", user.UserId);
                using var r = cmd.ExecuteReader();
                if (!r.Read() || !r.GetBoolean("is_active") || !StockControlRules.CanWrite(r.GetString("role")))
                    throw new InvalidOperationException("Account permissions changed. Sign in again.");
            }
            decimal current, initial;
            bool expiryRestricted, active, allowsDecimal;
            using (var cmd = new MySqlCommand(@"SELECT w.quantity,b.initial_quantity,p.is_active,u.allows_decimal,p.tracks_expiry,b.expiry_date,CURRENT_DATE() AS today
                FROM stock_batches b JOIN warehouse_stock w ON w.batch_id=b.batch_id
                JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id
                JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id
                WHERE b.batch_id=@id AND g.status='Completed' FOR UPDATE", connection, tx))
            {
                cmd.Parameters.AddWithValue("@id", batchId);
                using var r = cmd.ExecuteReader();
                if (!r.Read()) throw new InvalidOperationException("Completed batch not found.");
                current = r.GetDecimal("quantity"); initial = r.GetDecimal("initial_quantity"); active = r.GetBoolean("is_active"); allowsDecimal = r.GetBoolean("allows_decimal");
                DateTime? expiry = r.IsDBNull(r.GetOrdinal("expiry_date")) ? null : r.GetDateTime("expiry_date");
                expiryRestricted = WarehouseRules.IsRestricted(r.GetBoolean("tracks_expiry"), expiry, r.GetDateTime("today"));
            }
            bool recalled = false, recallFound = false;
            int latest = 0;
            decimal allowance = 0;
            using (var cmd = new MySqlCommand("SELECT event_id,action_type,quantity_before,quantity_after FROM stock_control_events WHERE batch_id=@id ORDER BY event_id DESC", connection, tx))
            {
                cmd.Parameters.AddWithValue("@id", batchId);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    if (latest == 0) latest = r.GetInt32("event_id");
                    string type = r.GetString("action_type");
                    if (!recallFound && StockControlRules.IsRecallAction(type)) { recalled = type == "Recall"; recallFound = true; }
                    if (type == "Count decrease" || type == "Count increase") allowance += r.GetDecimal("quantity_before") - r.GetDecimal("quantity_after");
                }
            }
            if (latest != expectedEvent || current != expectedQuantity) throw new InvalidOperationException("Stock changed. Refresh and select the batch again.");
            decimal next = StockControlRules.GetNewQuantity(action, amount, current, initial, allowance, recalled, expiryRestricted, active, allowsDecimal, reason);
            int eventId;
            using (var cmd = new MySqlCommand(@"INSERT INTO stock_control_events(batch_id,action_type,quantity_before,quantity_after,reason,created_by)
                VALUES(@batch,@action,@before,@after,@reason,@user)", connection, tx))
            {
                cmd.Parameters.AddWithValue("@batch", batchId); cmd.Parameters.AddWithValue("@action", action);
                cmd.Parameters.AddWithValue("@before", current); cmd.Parameters.AddWithValue("@after", next);
                cmd.Parameters.AddWithValue("@reason", reason.Trim()); cmd.Parameters.AddWithValue("@user", user.UserId);
                cmd.ExecuteNonQuery(); eventId = checked((int)cmd.LastInsertedId);
            }
            if (next != current)
            {
                using (var cmd = new MySqlCommand("UPDATE warehouse_stock SET quantity=@qty WHERE batch_id=@id AND quantity=@before", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@qty", next); cmd.Parameters.AddWithValue("@id", batchId); cmd.Parameters.AddWithValue("@before", current);
                    if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Stock changed. Refresh and try again.");
                }
                using (var cmd = new MySqlCommand(@"INSERT INTO stock_movements(batch_id,movement_type,quantity,reference_type,reference_id,created_by)
                    VALUES(@batch,@type,@qty,'StockControl',@ref,@user)", connection, tx))
                {
                    cmd.Parameters.AddWithValue("@batch", batchId); cmd.Parameters.AddWithValue("@type", action);
                    cmd.Parameters.AddWithValue("@qty", Math.Abs(next - current)); cmd.Parameters.AddWithValue("@ref", eventId); cmd.Parameters.AddWithValue("@user", user.UserId);
                    cmd.ExecuteNonQuery();
                }
            }
            tx.Commit();
        }
    }
}
