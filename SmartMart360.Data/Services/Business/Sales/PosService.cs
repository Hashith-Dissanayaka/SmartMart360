using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Sales;
using SmartMart360.Core.Services.Business.Sales;
using SmartMart360.Data.Database;
namespace SmartMart360.Data.Services.Business.Sales
{
    public sealed class CheckoutUncertainException : Exception
    {
        public CheckoutUncertainException(string message, Exception inner) : base(message, inner) { }
    }
    public class PosService
    {
        private static MySqlCommand Cmd(MySqlConnection c, MySqlTransaction t, string sql, params (string Name, object Value)[] args)
        { var cmd = new MySqlCommand(sql, c, t); foreach (var a in args) cmd.Parameters.AddWithValue(a.Name, a.Value); return cmd; }
        private static string Access(User user, MySqlConnection c, MySqlTransaction t, bool locked)
        {
            if (user == null || !user.IsActive || !PosRules.CanAccess(user.Role)) throw new InvalidOperationException("Access denied.");
            using var cmd = Cmd(c, t, "SELECT role,is_active FROM users WHERE user_id=@u" + (locked ? " FOR UPDATE" : ""), ("@u", user.UserId));
            using var r = cmd.ExecuteReader();
            if (!r.Read() || !r.GetBoolean("is_active") || r.GetString("role") != user.Role) throw new InvalidOperationException("Permissions changed. Sign in again.");
            return user.Role;
        }
        private const string Eligibility = "g.status='Completed' AND (b.expiry_date>CURRENT_DATE() OR (b.expiry_date IS NULL AND p.tracks_expiry=0))";
        private const string Recall = "COALESCE((SELECT e.action_type='Recall' FROM stock_control_events e WHERE e.batch_id=b.batch_id AND e.action_type IN ('Recall','Release recall') ORDER BY e.event_id DESC LIMIT 1),0)=0";
        public List<PosProduct> LoadProducts(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, false);
            var list = new List<PosProduct>();
            string sql = @"SELECT p.product_id,p.product_name,p.barcode,p.selling_price,u.unit_symbol,u.allows_decimal,COALESCE(a.qty,0) available
              FROM products p JOIN units u ON u.unit_id=p.base_unit_id LEFT JOIN
              (SELECT b.product_id,SUM(s.quantity) qty FROM rack_stock s JOIN smart_racks k ON k.rack_id=s.rack_id JOIN stock_batches b ON b.batch_id=s.batch_id AND b.product_id=k.product_id JOIN products p ON p.product_id=b.product_id JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id WHERE k.is_active=1 AND s.quantity>0 AND " + Eligibility + " AND " + Recall + @" GROUP BY b.product_id) a ON a.product_id=p.product_id
              WHERE p.is_active=1 AND u.is_active=1 AND p.selling_price>0 ORDER BY p.product_name,p.product_id";
            using (var cmd = Cmd(c, t, sql)) using (var r = cmd.ExecuteReader()) while (r.Read()) list.Add(new PosProduct { ProductId = r.GetInt32("product_id"), Name = r.GetString("product_name"), Barcode = r.GetString("barcode"), Price = r.GetDecimal("selling_price"), Unit = r.GetString("unit_symbol"), AllowsDecimal = r.GetBoolean("allows_decimal"), Available = r.GetDecimal("available") });
            t.Commit(); return list;
        }
        public Dictionary<int, byte[]> LoadProductImages(User user, IEnumerable<int> productIds)
        {
            int[] ids = productIds.Distinct().Take(48).ToArray();
            var images = new Dictionary<int, byte[]>();
            if (ids.Length == 0) return images;
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, false);
            string[] names = ids.Select((id, i) => "@img" + i).ToArray();
            using (var cmd = Cmd(c, t, "SELECT product_id,product_image FROM products WHERE is_active=1 AND product_id IN (" + string.Join(",", names) + ") AND product_image IS NOT NULL AND OCTET_LENGTH(product_image)<=2097152", ids.Select((id, i) => (names[i], (object)id)).ToArray()))
            using (var r = cmd.ExecuteReader()) while (r.Read()) images[r.GetInt32("product_id")] = (byte[])r["product_image"];
            t.Commit(); return images;
        }
        private static SaleReceipt ReadHeader(MySqlDataReader r) => new SaleReceipt { SaleId = r.GetInt32("sale_id"), Number = r.GetString("sale_number"), Cashier = r.GetString("cashier_name"), Date = r.GetDateTime("sold_at"), Subtotal = r.GetDecimal("subtotal"), Discount = r.GetDecimal("discount"), Total = r.GetDecimal("total"), Method = r.GetString("payment_method"), Paid = r.GetDecimal("paid"), Change = r.GetDecimal("change_amount"), Reference = r.IsDBNull(r.GetOrdinal("payment_reference")) ? "" : r.GetString("payment_reference") };
        private static SaleReceipt? Find(MySqlConnection c, MySqlTransaction t, string number, int userId, bool all)
        {
            SaleReceipt? receipt = null;
            using (var cmd = Cmd(c, t, "SELECT * FROM sales WHERE sale_number=@n AND (@all=1 OR cashier_id=@u)", ("@n", number), ("@u", userId), ("@all", all))) using (var r = cmd.ExecuteReader()) if (r.Read()) receipt = ReadHeader(r);
            if (receipt == null) return null;
            using (var cmd = Cmd(c, t, "SELECT * FROM sale_items WHERE sale_id=@id ORDER BY sale_item_id", ("@id", receipt.SaleId))) using (var r = cmd.ExecuteReader()) while (r.Read()) receipt.Lines.Add(new PosLine { ProductId = r.GetInt32("product_id"), Name = r.GetString("product_name"), Barcode = r.GetString("barcode"), Unit = r.GetString("unit_symbol"), Quantity = r.GetDecimal("quantity"), Price = r.GetDecimal("unit_price") });
            return receipt;
        }
        public SaleReceipt GetReceipt(User user, string number)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); string role = Access(user, c, t, false);
            var result = Find(c, t, number, user.UserId, role == "Manager") ?? throw new InvalidOperationException("Receipt not found or access denied."); t.Commit(); return result;
        }
        public List<SaleReceipt> History(User user, DateTime from, DateTime through)
        {
            if (through.Date < from.Date || through.Date - from.Date > TimeSpan.FromDays(366)) throw new ArgumentException("Select a valid date range of at most 367 days.");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); string role = Access(user, c, t, false); var list = new List<SaleReceipt>();
            using (var cmd = Cmd(c, t, "SELECT * FROM sales WHERE sold_at>=@from AND sold_at<@until AND (@all=1 OR cashier_id=@u) ORDER BY sold_at DESC,sale_id DESC LIMIT 1000", ("@from", from.Date), ("@until", through.Date.AddDays(1)), ("@all", role == "Manager"), ("@u", user.UserId))) using (var r = cmd.ExecuteReader()) while (r.Read()) list.Add(ReadHeader(r)); t.Commit(); return list;
        }
        public SaleReceipt Checkout(User user, string number, IReadOnlyList<PosLine> cart, decimal discount, string method, decimal paid, string reference, int? heldRevision = null)
        {
            if (number == null || number.Length != 36 || !number.StartsWith("POS-") || !Guid.TryParseExact(number.Substring(4), "N", out _)) throw new ArgumentException("Invalid checkout identifier.");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); string role = Access(user, c, t, true);
            // User row is locked, so a retry from this cashier cannot create a second bill with this identifier.
            var previous = Find(c, t, number, user.UserId, false); if (previous != null) { t.Commit(); return previous; }
            int shiftId = RequireShift(c, t, user.UserId);
            ValidateHeldForCheckout(c, t, user.UserId, number, heldRevision);
            if (cart == null || cart.Count == 0 || cart.Count > 200 || cart.Select(x => x.ProductId).Distinct().Count() != cart.Count) throw new ArgumentException("Cart must contain 1–200 distinct products.");
            var lines = new List<PosLine>(); decimal subtotal = 0;
            foreach (var requested in cart.OrderBy(x => x.ProductId))
            {
                using var cmd = Cmd(c, t, @"SELECT p.product_name,p.barcode,p.selling_price,p.is_active,u.is_active unit_active,u.unit_symbol,u.allows_decimal FROM products p JOIN units u ON u.unit_id=p.base_unit_id WHERE p.product_id=@p FOR UPDATE", ("@p", requested.ProductId)); using var r = cmd.ExecuteReader();
                if (!r.Read() || !r.GetBoolean("is_active") || !r.GetBoolean("unit_active")) throw new InvalidOperationException("A cart product is no longer active. Refresh cart.");
                decimal price = r.GetDecimal("selling_price"); string unit = r.GetString("unit_symbol"); bool fractional = r.GetBoolean("allows_decimal");
                if (price != requested.Price || unit != requested.Unit || fractional != requested.AllowsDecimal) throw new InvalidOperationException("Product price or unit changed. Refresh and rebuild cart.");
                var line = new PosLine { ProductId = requested.ProductId, Name = r.GetString("product_name"), Barcode = r.GetString("barcode"), Unit = unit, AllowsDecimal = fractional, Price = price, Quantity = requested.Quantity }; subtotal += PosRules.LineTotal(line.Quantity, price, fractional); lines.Add(line);
            }
            decimal total = PosRules.Net(subtotal, discount, role), change = PosRules.Change(total, method, paid, reference);
            int saleId;
            using (var cmd = Cmd(c, t, @"INSERT INTO sales(sale_number,cashier_id,cashier_name,subtotal,discount,total,payment_method,paid,change_amount,payment_reference) SELECT @n,user_id,full_name,@s,@d,@total,@m,@paid,@change,@ref FROM users WHERE user_id=@u", ("@n", number), ("@s", subtotal), ("@d", discount), ("@total", total), ("@m", method), ("@paid", paid), ("@change", change), ("@ref", method == "Cash" ? (object)DBNull.Value : reference.Trim()), ("@u", user.UserId))) { if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Cashier missing."); saleId = checked((int)cmd.LastInsertedId); }
            var batchMovements = new Dictionary<int, decimal>();
            foreach (var line in lines)
            {
                // Lock rack and batch rows before recall lookup. Recall changes use the same batch row lock.
                var lots = new List<(int Rack, int Batch, decimal Qty, decimal Cost)>();
                using (var cmd = Cmd(c, t, @"SELECT k.rack_id,b.batch_id,s.quantity,b.actual_unit_cost FROM rack_stock s JOIN smart_racks k ON k.rack_id=s.rack_id JOIN stock_batches b ON b.batch_id=s.batch_id AND b.product_id=k.product_id JOIN products p ON p.product_id=b.product_id JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id WHERE k.product_id=@p AND k.is_active=1 AND s.quantity>0 AND " + Eligibility + " ORDER BY b.expiry_date IS NULL,b.expiry_date,b.received_date,b.batch_id,k.rack_id FOR UPDATE", ("@p", line.ProductId))) using (var r = cmd.ExecuteReader()) while (r.Read()) lots.Add((r.GetInt32("rack_id"), r.GetInt32("batch_id"), r.GetDecimal("quantity"), r.GetDecimal("actual_unit_cost")));
                var allowed = new List<(int Rack, int Batch, decimal Qty, decimal Cost)>();
                foreach (var lot in lots) { using var check = Cmd(c, t, "SELECT COALESCE((SELECT action_type='Recall' FROM stock_control_events WHERE batch_id=@b AND action_type IN ('Recall','Release recall') ORDER BY event_id DESC LIMIT 1),0)", ("@b", lot.Batch)); if (!Convert.ToBoolean(check.ExecuteScalar())) allowed.Add(lot); }
                if (allowed.Sum(x => x.Qty) < line.Quantity) throw new InvalidOperationException("Insufficient usable rack stock for " + line.Name + ". No sale recorded.");
                int itemId; using (var cmd = Cmd(c, t, "INSERT INTO sale_items(sale_id,product_id,product_name,barcode,unit_symbol,quantity,unit_price,line_total) VALUES(@s,@p,@n,@b,@u,@q,@price,@total)", ("@s", saleId), ("@p", line.ProductId), ("@n", line.Name), ("@b", line.Barcode), ("@u", line.Unit), ("@q", line.Quantity), ("@price", line.Price), ("@total", line.Total))) { cmd.ExecuteNonQuery(); itemId = checked((int)cmd.LastInsertedId); }
                decimal left = line.Quantity;
                foreach (var lot in allowed)
                {
                    if (left == 0) break; decimal take = Math.Min(left, lot.Qty);
                    using (var cmd = Cmd(c, t, "UPDATE rack_stock SET quantity=quantity-@q WHERE rack_id=@r AND batch_id=@b AND quantity>=@q", ("@q", take), ("@r", lot.Rack), ("@b", lot.Batch))) if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Rack stock changed. Retry.");
                    using (var cmd = Cmd(c, t, "INSERT INTO sale_allocations(sale_item_id,rack_id,batch_id,quantity,unit_cost) VALUES(@i,@r,@b,@q,@c)", ("@i", itemId), ("@r", lot.Rack), ("@b", lot.Batch), ("@q", take), ("@c", lot.Cost))) cmd.ExecuteNonQuery();
                    batchMovements[lot.Batch] = batchMovements.TryGetValue(lot.Batch, out decimal existing) ? existing + take : take; left -= take;
                }
                if (left != 0) throw new InvalidOperationException("Allocation incomplete. Sale rolled back.");
            }
            foreach (var m in batchMovements) using (var cmd = Cmd(c, t, "INSERT INTO stock_movements(batch_id,movement_type,quantity,reference_type,reference_id,created_by) VALUES(@b,'Sale',@q,'POS Sale',@s,@u)", ("@b", m.Key), ("@q", m.Value), ("@s", saleId), ("@u", user.UserId))) cmd.ExecuteNonQuery();
            using (var link = Cmd(c, t, "INSERT INTO pos_shift_sales(sale_id,shift_id) VALUES(@s,@h)", ("@s", saleId), ("@h", shiftId))) link.ExecuteNonQuery();
            if (heldRevision.HasValue) using (var held = Cmd(c, t, "UPDATE pos_held_bills SET state='Completed' WHERE bill_number=@n AND cashier_id=@u AND revision=@v AND state='Held'", ("@n", number), ("@u", user.UserId), ("@v", heldRevision.Value))) if (held.ExecuteNonQuery() != 1) throw new InvalidOperationException("Held bill changed. Reload.");
            var receipt = Find(c, t, number, user.UserId, false) ?? throw new InvalidOperationException("Receipt could not be read.");
            try { t.Commit(); } catch (Exception e) { throw new CheckoutUncertainException("Checkout result could not be confirmed. Retry the SAME checkout number or verify Sales History before accepting another payment: " + number, e); }
            return receipt;
        }

        private static int RequireShift(MySqlConnection c, MySqlTransaction t, int userId)
        {
            using var cmd = Cmd(c, t, "SELECT shift_id FROM pos_shifts WHERE cashier_id=@u AND closed_at IS NULL FOR UPDATE", ("@u", userId));
            var id = cmd.ExecuteScalar(); if (id == null) throw new InvalidOperationException("Open a cashier shift before billing, holding, recalling or refunding."); int shiftId = Convert.ToInt32(id);
            using var pending = Cmd(c, t, "SELECT COUNT(*) FROM pos_shift_cash_counts WHERE shift_id=@i AND status='Pending'", ("@i", shiftId));
            if (Convert.ToInt32(pending.ExecuteScalar()) > 0) throw new InvalidOperationException("Shift cash count submitted. Manager review is required before further transactions.");
            return shiftId;
        }
        private static void ValidateHeldForCheckout(MySqlConnection c, MySqlTransaction t, int userId, string number, int? revision)
        {
            using var cmd = Cmd(c, t, "SELECT cashier_id,revision,state FROM pos_held_bills WHERE bill_number=@n FOR UPDATE", ("@n", number)); using var r = cmd.ExecuteReader();
            if (!r.Read()) { if (revision.HasValue) throw new InvalidOperationException("Held bill no longer exists."); return; }
            if (!revision.HasValue || r.GetInt32("cashier_id") != userId || r.GetInt32("revision") != revision.Value || r.GetString("state") != "Held") throw new InvalidOperationException("Held bill changed or was cancelled. Reload it.");
        }
        public HeldBill Hold(User user, string number, string label, List<PosLine> lines, decimal discount, int? revision)
        {
            if (number.Length != 36 || !number.StartsWith("POS-") || !Guid.TryParseExact(number.Substring(4), "N", out _)) throw new ArgumentException("Invalid bill number.");
            label = label.Trim(); if (label.Length == 0 || label.Length > 100 || lines.Count < 1 || lines.Count > 200 || lines.Select(x => x.ProductId).Distinct().Count() != lines.Count) throw new ArgumentException("Enter a bill label and 1–200 distinct items.");
            decimal subtotal = lines.Sum(x => PosRules.LineTotal(x.Quantity, x.Price, x.AllowsDecimal)); PosRules.Net(subtotal, discount, user.Role);
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true);
            RequireShift(c, t, user.UserId);
            if (Find(c, t, number, user.UserId, false) != null) throw new InvalidOperationException("Bill already completed. Check Sales History.");
            ValidateHeldForCheckout(c, t, user.UserId, number, revision);
            string json = JsonSerializer.Serialize(lines); int next = revision.HasValue ? checked(revision.Value + 1) : 1;
            string sql = revision.HasValue ? "UPDATE pos_held_bills SET label=@l,cart_json=@j,discount=@d,revision=@v WHERE bill_number=@n AND cashier_id=@u AND state='Held'" : "INSERT INTO pos_held_bills(bill_number,cashier_id,label,cart_json,discount,revision) VALUES(@n,@u,@l,@j,@d,@v)";
            using (var cmd = Cmd(c, t, sql, ("@l", label), ("@j", json), ("@d", discount), ("@v", next), ("@n", number), ("@u", user.UserId))) if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Hold failed.");
            t.Commit(); return new HeldBill { Number = number, Label = label, Revision = next, Lines = lines, Discount = discount };
        }
        public List<HeldBill> Held(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true); RequireShift(c, t, user.UserId); var result = new List<HeldBill>();
            using (var cmd = Cmd(c, t, "SELECT * FROM pos_held_bills WHERE cashier_id=@u AND state='Held' ORDER BY updated_at DESC LIMIT 200", ("@u", user.UserId))) using (var r = cmd.ExecuteReader()) while (r.Read()) result.Add(new HeldBill { Number = r.GetString("bill_number"), Label = r.GetString("label"), Updated = r.GetDateTime("updated_at"), Discount = r.GetDecimal("discount"), Revision = r.GetInt32("revision"), Lines = JsonSerializer.Deserialize<List<PosLine>>(r.GetString("cart_json")) ?? throw new InvalidOperationException("Invalid held bill.") });
            t.Commit(); return result;
        }
        public void CancelHold(User user, HeldBill bill)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true); RequireShift(c, t, user.UserId); ValidateHeldForCheckout(c, t, user.UserId, bill.Number, bill.Revision);
            using (var cmd = Cmd(c, t, "UPDATE pos_held_bills SET state='Cancelled' WHERE bill_number=@n AND cashier_id=@u", ("@n", bill.Number), ("@u", user.UserId))) cmd.ExecuteNonQuery(); t.Commit();
        }
        private static PosShift? ReadShift(MySqlConnection c, MySqlTransaction t, int id)
        {
            using var cmd = Cmd(c, t, @"SELECT h.*,u.full_name,EXISTS(SELECT 1 FROM pos_shift_cash_counts a WHERE a.shift_id=h.shift_id AND a.status='Pending') pending_review,COALESCE((SELECT SUM(s.total) FROM pos_shift_sales l JOIN sales s ON s.sale_id=l.sale_id WHERE l.shift_id=h.shift_id AND s.payment_method='Cash'),0) cash_sales,COALESCE((SELECT SUM(s.total) FROM pos_shift_sales l JOIN sales s ON s.sale_id=l.sale_id WHERE l.shift_id=h.shift_id AND s.payment_method='Card'),0) card_sales,COALESCE((SELECT SUM(refund_amount) FROM pos_refunds r WHERE r.shift_id=h.shift_id AND r.payment_method='Cash'),0) cash_refunds,COALESCE((SELECT SUM(refund_amount) FROM pos_refunds r WHERE r.shift_id=h.shift_id AND r.payment_method='Card'),0) card_refunds FROM pos_shifts h JOIN users u ON u.user_id=h.cashier_id WHERE h.shift_id=@i", ("@i", id)); using var r = cmd.ExecuteReader(); if (!r.Read()) return null;
            return new PosShift { Id = id, PendingReview = r.GetBoolean("pending_review"), Cashier = r.GetString("full_name"), Opened = r.GetDateTime("opened_at"), Opening = r.GetDecimal("opening_cash"), CashSales = r.GetDecimal("cash_sales"), CardSales = r.GetDecimal("card_sales"), CashRefunds = r.GetDecimal("cash_refunds"), CardRefunds = r.GetDecimal("card_refunds"), Closed = r.IsDBNull(r.GetOrdinal("closed_at")) ? null : r.GetDateTime("closed_at"), Counted = r.IsDBNull(r.GetOrdinal("counted_cash")) ? null : r.GetDecimal("counted_cash") };
        }
        public PosShift? CurrentShift(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, false);
            object? id; using (var cmd = Cmd(c, t, "SELECT shift_id FROM pos_shifts WHERE cashier_id=@u AND closed_at IS NULL", ("@u", user.UserId))) id = cmd.ExecuteScalar(); var result = id == null ? null : ReadShift(c, t, Convert.ToInt32(id)); t.Commit();
            // Only blind-count identity/status is needed by the workspace.
            return result == null ? null : new PosShift { Id = result.Id, Cashier = result.Cashier, Opened = result.Opened, PendingReview = result.PendingReview };
        }
        public PosShift OpenShift(User user, decimal opening)
        {
            if (!PosRules.ValidMoney(opening)) throw new ArgumentException("Invalid opening cash."); using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true);
            int id; using (var cmd = Cmd(c, t, "INSERT INTO pos_shifts(cashier_id,opening_cash) VALUES(@u,@v)", ("@u", user.UserId), ("@v", opening))) { cmd.ExecuteNonQuery(); id = checked((int)cmd.LastInsertedId); }
            var result = ReadShift(c, t, id)!; t.Commit(); return result;
        }
        public bool SubmitShiftCount(User user, int expectedId, int[] counts, string note)
        {
            decimal counted = PosRules.CashCountTotal(counts); note = (note ?? "").Trim();
            if (note.Length == 0 || note.Length > 500) throw new ArgumentException("Enter a cash count declaration (1–500 characters).");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); Access(user, c, t, true);
            int id = RequireShift(c, t, user.UserId); if (id != expectedId) throw new InvalidOperationException("Shift changed. Reload."); var shift = ReadShift(c, t, id)!;
            if (!PosRules.ValidMoney(shift.Expected)) throw new InvalidOperationException("Invalid ledger balance. Contact Manager.");
            bool matched = PosRules.CanAutoCloseShift(shift.Expected, counted);
            using (var cmd = Cmd(c, t, @"INSERT INTO pos_shift_cash_counts(shift_id,submitted_by,denomination_counts,counted_cash,expected_cash,cashier_note,status)
              VALUES(@i,@u,@j,@v,@e,@n,@s)", ("@i", id), ("@u", user.UserId), ("@j", JsonSerializer.Serialize(counts)), ("@v", counted), ("@e", shift.Expected), ("@n", note), ("@s", matched ? "AutoClosed" : "Pending"))) if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Cash count not saved.");
            if (matched) FinalizeShift(c, t, id, shift.Expected, counted, note);
            t.Commit(); return matched;
        }
        private static void FinalizeShift(MySqlConnection c, MySqlTransaction t, int id, decimal expected, decimal counted, string note)
        {
            using var cmd = Cmd(c, t, "UPDATE pos_shifts SET closed_at=CURRENT_TIMESTAMP,expected_cash=@e,counted_cash=@v,close_note=@n WHERE shift_id=@i AND closed_at IS NULL", ("@e", expected), ("@v", counted), ("@n", note), ("@i", id));
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Shift changed. Reload.");
        }
        public List<ShiftCashReview> ShiftCountHistory(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); if (Access(user, c, t, false) != "Manager") throw new InvalidOperationException("Manager only.");
            var list = new List<ShiftCashReview>();
            using (var cmd = Cmd(c, t, @"SELECT a.*,u.full_name cashier_name,COALESCE(v.full_name,'') reviewer_name FROM pos_shift_cash_counts a JOIN users u ON u.user_id=a.submitted_by LEFT JOIN users v ON v.user_id=a.reviewed_by WHERE a.status='Pending' OR a.shift_id IN (SELECT recent.shift_id FROM (SELECT shift_id FROM pos_shift_cash_counts WHERE status<>'Pending' ORDER BY submitted_at DESC,shift_id DESC LIMIT 200) recent) ORDER BY (a.status='Pending') DESC,a.submitted_at DESC,a.shift_id DESC")) using (var r = cmd.ExecuteReader()) while (r.Read()) list.Add(new ShiftCashReview { ShiftId = r.GetInt32("shift_id"), SubmittedBy = r.GetInt32("submitted_by"), Cashier = r.GetString("cashier_name"), Submitted = r.GetDateTime("submitted_at"), Counted = r.GetDecimal("counted_cash"), Expected = r.GetDecimal("expected_cash"), Note = r.GetString("cashier_note"), Status = r.GetString("status"), Counts = JsonSerializer.Deserialize<int[]>(r.GetString("denomination_counts")) ?? Array.Empty<int>(), Reviewer = r.GetString("reviewer_name"), Reviewed = r.IsDBNull(r.GetOrdinal("reviewed_at")) ? null : r.GetDateTime("reviewed_at"), ReviewNote = r.IsDBNull(r.GetOrdinal("review_note")) ? "" : r.GetString("review_note") });
            t.Commit(); return list;
        }
        public void ApproveShiftCount(User user, int shiftId, string reviewNote)
        {
            reviewNote = (reviewNote ?? "").Trim(); if (reviewNote.Length == 0 || reviewNote.Length > 500) throw new ArgumentException("Record the review decision and any discrepancy explanation (1–500 characters).");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); string role = Access(user, c, t, true); if (role != "Manager") throw new InvalidOperationException("Manager only.");
            // Serialize with checkout and the original submission via the shift row.
            using (var cmd = Cmd(c, t, "SELECT shift_id FROM pos_shifts WHERE shift_id=@i AND closed_at IS NULL FOR UPDATE", ("@i", shiftId))) if (cmd.ExecuteScalar() == null) throw new InvalidOperationException("Shift already closed or missing. Refresh.");
            decimal expected, counted; int submitted; string note; int[] counts;
            using (var cmd = Cmd(c, t, "SELECT * FROM pos_shift_cash_counts WHERE shift_id=@i AND status='Pending' FOR UPDATE", ("@i", shiftId))) using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) throw new InvalidOperationException("No pending count. Refresh."); submitted = r.GetInt32("submitted_by"); expected = r.GetDecimal("expected_cash"); counted = r.GetDecimal("counted_cash"); note = r.GetString("cashier_note"); counts = JsonSerializer.Deserialize<int[]>(r.GetString("denomination_counts")) ?? Array.Empty<int>();
            }
            if (!PosRules.CanApproveShift(role, user.UserId, submitted)) throw new InvalidOperationException("A different Manager must approve this count.");
            if (PosRules.CashCountTotal(counts) != counted || ReadShift(c, t, shiftId)!.Expected != expected) throw new InvalidOperationException("Count or ledger changed after submission. Investigate before closing.");
            using (var cmd = Cmd(c, t, "UPDATE pos_shift_cash_counts SET status='Approved',reviewed_by=@u,reviewed_at=CURRENT_TIMESTAMP,review_note=@n WHERE shift_id=@i AND status='Pending'", ("@u", user.UserId), ("@n", reviewNote), ("@i", shiftId))) if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Review changed. Refresh.");
            FinalizeShift(c, t, shiftId, expected, counted, note); t.Commit();
        }
        public List<RefundLine> RefundLines(User user, string saleNumber)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); if (Access(user, c, t, false) != "Manager") throw new InvalidOperationException("Manager only."); var result = new List<RefundLine>();
            using (var cmd = Cmd(c, t, @"SELECT i.sale_item_id,i.product_name,i.unit_symbol,i.quantity,COALESCE((SELECT SUM(r.quantity) FROM pos_refunds r WHERE r.sale_item_id=i.sale_item_id),0) returned FROM sale_items i JOIN sales s ON s.sale_id=i.sale_id WHERE s.sale_number=@n ORDER BY i.sale_item_id", ("@n", saleNumber))) using (var r = cmd.ExecuteReader()) while (r.Read()) result.Add(new RefundLine { ItemId = r.GetInt32("sale_item_id"), Name = r.GetString("product_name"), Unit = r.GetString("unit_symbol"), Sold = r.GetDecimal("quantity"), Returned = r.GetDecimal("returned") }); t.Commit(); return result;
        }
        public RefundReceipt Refund(User user, string number, string saleNumber, int itemId, decimal quantity, string reason, string reference, decimal? confirmedAmount = null)
        {
            if (number.Length != 36 || !number.StartsWith("REF-") || !Guid.TryParseExact(number.Substring(4), "N", out _)) throw new ArgumentException("Invalid refund identifier."); reason = reason.Trim(); reference = reference.Trim(); if (reason.Length < 1 || reason.Length > 500 || reference.Length > 100) throw new ArgumentException("Return reason required; reference maximum 100 characters.");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); if (Access(user, c, t, true) != "Manager") throw new InvalidOperationException("Manager only.");
            // Retry after an uncertain commit returns the original refund, not another payment.
            using (var cmd = Cmd(c, t, "SELECT refund_amount,payment_method FROM pos_refunds WHERE refund_number=@n AND manager_id=@u", ("@n", number), ("@u", user.UserId))) using (var r = cmd.ExecuteReader()) if (r.Read()) return new RefundReceipt { Number = number, Amount = r.GetDecimal("refund_amount"), Method = r.GetString("payment_method") };
            int shiftId = RequireShift(c, t, user.UserId), saleId; decimal subtotal, net; string method;
            using (var cmd = Cmd(c, t, "SELECT sale_id,subtotal,total,payment_method FROM sales WHERE sale_number=@n FOR UPDATE", ("@n", saleNumber))) using (var r = cmd.ExecuteReader()) { if (!r.Read()) throw new ArgumentException("Receipt not found."); saleId = r.GetInt32("sale_id"); subtotal = r.GetDecimal("subtotal"); net = r.GetDecimal("total"); method = r.GetString("payment_method"); }
            decimal sold, lineTotal, prior; bool fractional;
            using (var cmd = Cmd(c, t, @"SELECT i.quantity,i.line_total,COALESCE((SELECT SUM(quantity) FROM pos_refunds r WHERE r.sale_item_id=i.sale_item_id),0) returned,COALESCE((SELECT u.allows_decimal FROM products p JOIN units u ON u.unit_id=p.base_unit_id WHERE p.product_id=i.product_id AND u.unit_symbol=i.unit_symbol),0) fractional FROM sale_items i WHERE i.sale_id=@s AND i.sale_item_id=@i", ("@s", saleId), ("@i", itemId))) using (var r = cmd.ExecuteReader()) { if (!r.Read()) throw new ArgumentException("Receipt line not found."); sold = r.GetDecimal("quantity"); lineTotal = r.GetDecimal("line_total"); prior = r.GetDecimal("returned"); fractional = r.GetBoolean("fractional"); }
            if (!PosRules.ValidQuantity(quantity, fractional || decimal.Truncate(sold) != sold)) throw new ArgumentException("Invalid return quantity."); decimal gross = PosRules.RefundPortion(lineTotal, sold, prior, quantity), priorGross, priorRefund;
            using (var cmd = Cmd(c, t, "SELECT COALESCE(SUM(r.gross_portion),0) gross,COALESCE(SUM(r.refund_amount),0) net FROM pos_refunds r JOIN sale_items i ON i.sale_item_id=r.sale_item_id WHERE i.sale_id=@s", ("@s", saleId))) using (var r = cmd.ExecuteReader()) { r.Read(); priorGross = r.GetDecimal("gross"); priorRefund = r.GetDecimal("net"); }
            decimal amount = PosRules.RefundNet(subtotal, net, priorGross, gross, priorRefund);
            if (!confirmedAmount.HasValue) return new RefundReceipt { Number = number, Amount = amount, Method = method }; // quote only; no writes
            if (confirmedAmount.Value != amount) throw new InvalidOperationException("Refund amount changed. Obtain a new quote; do not pay twice.");
            if (method == "Card" && reference.Length == 0) throw new ArgumentException("Approved external card refund reference required.");
            if (method == "Cash" && ReadShift(c, t, shiftId)!.Expected < amount) throw new InvalidOperationException("Insufficient expected cash in this shift.");
            using (var cmd = Cmd(c, t, "INSERT INTO pos_refunds(refund_number,sale_item_id,manager_id,shift_id,quantity,gross_portion,refund_amount,payment_method,external_reference,reason) VALUES(@n,@i,@u,@h,@q,@g,@a,@m,@r,@why)", ("@n", number), ("@i", itemId), ("@u", user.UserId), ("@h", shiftId), ("@q", quantity), ("@g", gross), ("@a", amount), ("@m", method), ("@r", method == "Cash" ? (object)DBNull.Value : reference), ("@why", reason))) cmd.ExecuteNonQuery();
            try { t.Commit(); } catch (Exception e) { throw new CheckoutUncertainException("Refund result uncertain. Retry the SAME refund number before paying again: " + number, e); }
            return new RefundReceipt { Number = number, Amount = amount, Method = method };
        }
        public PosAnalytics Analytics(User user, DateTime date)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted); string role = Access(user, c, t, false); var a = new PosAnalytics();
            using (var cmd = Cmd(c, t, "SELECT HOUR(sold_at) h,payment_method,COUNT(*) n,SUM(total) revenue FROM sales WHERE sold_at>=@d AND sold_at<@e AND (@all=1 OR cashier_id=@u) GROUP BY HOUR(sold_at),payment_method", ("@d", date.Date), ("@e", date.Date.AddDays(1)), ("@all", role == "Manager"), ("@u", user.UserId))) using (var r = cmd.ExecuteReader()) while (r.Read()) { decimal total = r.GetDecimal("revenue"); a.HourlyRevenue[r.GetInt32("h")] += total; a.Bills += r.GetInt32("n"); if (r.GetString("payment_method") == "Cash") a.Cash += total; else a.Card += total; }
            using (var cmd = Cmd(c, t, "SELECT HOUR(r.refunded_at) h,SUM(r.refund_amount) amount FROM pos_refunds r JOIN sale_items i ON i.sale_item_id=r.sale_item_id JOIN sales s ON s.sale_id=i.sale_id WHERE r.refunded_at>=@d AND r.refunded_at<@e AND (@all=1 OR s.cashier_id=@u) GROUP BY HOUR(r.refunded_at)", ("@d", date.Date), ("@e", date.Date.AddDays(1)), ("@all", role == "Manager"), ("@u", user.UserId))) using (var r = cmd.ExecuteReader()) while (r.Read()) { decimal amount = r.GetDecimal("amount"); a.HourlyRefunds[r.GetInt32("h")] = amount; a.Refunds += amount; }
            t.Commit(); return a;
        }
    }
}
