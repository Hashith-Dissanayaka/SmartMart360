using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories.Business.Purchasing;

namespace SmartMart360.Data.Services.Business.Purchasing
{
    // All writes lock the parent PO first, using the same ordering as PurchaseOrderService.
    public class GoodsReceivingService
    {
        private readonly PurchaseOrderRepository orders = new();
        private const string HeaderQuery = @"SELECT g.*, po.po_number, po.supplier_name_snapshot,
            u.full_name creator_name, c.full_name confirmer_name, a.full_name canceller_name,
            (g.status='Draft' AND EXISTS(SELECT 1 FROM grn_items gi JOIN purchase_order_items oi ON oi.purchase_order_item_id=gi.purchase_order_item_id
                WHERE gi.grn_id=g.grn_id AND gi.accepted_base_quantity>0 AND gi.actual_purchase_cost<>oi.order_purchase_cost)) price_review_required
            FROM goods_received_notes g JOIN purchase_orders po ON po.purchase_order_id=g.purchase_order_id
            JOIN users u ON u.user_id=g.created_by LEFT JOIN users c ON c.user_id=g.confirmed_by
            LEFT JOIN users a ON a.user_id=g.cancelled_by";

        private static MySqlCommand Command(MySqlConnection con, MySqlTransaction tx, string sql, params (string, object?)[] args)
        {
            var cmd = new MySqlCommand(sql, con, tx);
            foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }
        private static int Execute(MySqlConnection con, MySqlTransaction tx, string sql, params (string, object?)[] args)
        {
            using var cmd = Command(con, tx, sql, args);
            return cmd.ExecuteNonQuery();
        }
        private static int Insert(MySqlConnection con, MySqlTransaction tx, string sql, params (string, object?)[] args)
        {
            using var cmd = Command(con, tx, sql, args);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Insert failed.");
            return checked((int)cmd.LastInsertedId);
        }
        private static string? Optional(MySqlDataReader r, string col) => r.IsDBNull(r.GetOrdinal(col)) ? null : r.GetString(col);
        private static DateTime? OptionalDate(MySqlDataReader r, string col) => r.IsDBNull(r.GetOrdinal(col)) ? null : r.GetDateTime(col);
        private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        private static void CheckAccess(User user, bool write, MySqlConnection con, MySqlTransaction tx)
        {
            if (user == null || !user.IsActive || user.UserId <= 0 || !GoodsReceivingRules.CanAccess(user.Role))
                throw new InvalidOperationException("You do not have access to goods receiving.");
            using var cmd = Command(con, tx, "SELECT role,is_active FROM users WHERE user_id=@id" + (write ? " FOR UPDATE" : ""), ("@id", user.UserId));
            using var r = cmd.ExecuteReader();
            if (!r.Read() || !r.GetBoolean("is_active") || r.GetString("role") != user.Role)
                throw new InvalidOperationException("Your account has changed. Sign in again.");
        }
        private PurchaseOrder RequireOrder(int id, bool locked, MySqlConnection con, MySqlTransaction tx) =>
            orders.GetOrder(id, locked, con, tx) ?? throw new InvalidOperationException("Purchase order not found.");
        private static GoodsReceivedNote ReadHeader(MySqlDataReader r) => new()
        {
            GrnId = r.GetInt32("grn_id"),
            GrnNumber = Optional(r, "grn_number") ?? "",
            PurchaseOrderId = r.GetInt32("purchase_order_id"),
            PoNumber = r.GetString("po_number"),
            SupplierName = r.GetString("supplier_name_snapshot"),
            DeliveryReference = r.GetString("delivery_reference"),
            InvoiceNumber = Optional(r, "invoice_number"),
            ReceivedDate = r.GetDateTime("received_date"),
            Notes = Optional(r, "notes"),
            Status = r.GetString("status"),
            AcceptedTotal = r.GetDecimal("accepted_total"),
            CreditDays = r.GetInt32("credit_days_snapshot"),
            CreatedBy = r.GetInt32("created_by"),
            CreatorName = r.GetString("creator_name"),
            CreatedAt = r.GetDateTime("created_at"),
            ConfirmedBy = r.IsDBNull(r.GetOrdinal("confirmed_by")) ? null : r.GetInt32("confirmed_by"),
            ConfirmerName = Optional(r, "confirmer_name"),
            ConfirmedAt = OptionalDate(r, "confirmed_at"),
            CancellationReason = Optional(r, "cancellation_reason"),
            CancelledByName = Optional(r, "canceller_name"),
            CancelledAt = OptionalDate(r, "cancelled_at"),
            PriceReviewRequired = r.GetBoolean("price_review_required"),
            Revision = r.GetInt32("revision")
        };
        private static GoodsReceivedNote ReadNote(int id, MySqlConnection con, MySqlTransaction tx)
        {
            GoodsReceivedNote note;
            using (var cmd = Command(con, tx, HeaderQuery + " WHERE g.grn_id=@id", ("@id", id)))
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) throw new InvalidOperationException("GRN not found. Refresh the list.");
                note = ReadHeader(r);
            }
            using var items = Command(con, tx, @"SELECT g.*, i.product_name_snapshot,i.base_unit_snapshot,i.purchase_unit_snapshot,i.conversion_factor,i.order_purchase_cost,b.batch_id stock_batch_id
                FROM grn_items g JOIN purchase_order_items i ON i.purchase_order_item_id=g.purchase_order_item_id
                LEFT JOIN stock_batches b ON b.grn_item_id=g.grn_item_id WHERE g.grn_id=@id ORDER BY g.grn_item_id", ("@id", id));
            using var reader = items.ExecuteReader();
            while (reader.Read()) note.Items.Add(new GoodsReceivedItem
            {
                GrnItemId = reader.GetInt32("grn_item_id"),
                StockBatchId = reader.IsDBNull(reader.GetOrdinal("stock_batch_id")) ? null : reader.GetInt32("stock_batch_id"),
                PurchaseOrderItemId = reader.GetInt32("purchase_order_item_id"),
                ProductId = reader.GetInt32("product_id"),
                ProductName = reader.GetString("product_name_snapshot"),
                BaseUnit = reader.GetString("base_unit_snapshot"),
                PurchaseUnit = reader.GetString("purchase_unit_snapshot"),
                ConversionFactor = reader.GetDecimal("conversion_factor"),
                ApprovedPurchaseCost = reader.GetDecimal("order_purchase_cost"),
                ReceivedQuantity = reader.GetDecimal("received_base_quantity"),
                RejectedQuantity = reader.GetDecimal("rejected_base_quantity"),
                ActualPurchaseCost = reader.GetDecimal("actual_purchase_cost"),
                ActualUnitCost = reader.GetDecimal("actual_unit_cost"),
                LineTotal = reader.GetDecimal("line_total"),
                SupplierBatchNumber = Optional(reader, "supplier_batch_number"),
                ExpiryDate = OptionalDate(reader, "expiry_date"),
                RejectionReason = Optional(reader, "rejection_reason"),
                PriceChangeReason = Optional(reader, "price_change_reason")
            });
            return note;
        }
        private static List<ReceiptOrderLine> ReadLines(PurchaseOrder order, MySqlConnection con, MySqlTransaction tx)
        {
            // Sum only committed receipts; drafts and rejected quantities never reserve stock.
            var sums = new Dictionary<int, decimal>();
            using (var cmd = Command(con, tx, @"SELECT i.purchase_order_item_id,SUM(i.accepted_base_quantity) accepted
                FROM grn_items i JOIN goods_received_notes g ON g.grn_id=i.grn_id
                WHERE g.purchase_order_id=@id AND g.status='Completed' GROUP BY i.purchase_order_item_id", ("@id", order.PurchaseOrderId)))
            using (var r = cmd.ExecuteReader()) while (r.Read()) sums.Add(r.GetInt32("purchase_order_item_id"), r.GetDecimal("accepted"));
            var lines = new List<ReceiptOrderLine>();
            foreach (var item in order.Items)
            {
                using var cmd = Command(con, tx, "SELECT tracks_expiry FROM products WHERE product_id=@id", ("@id", item.ProductId));
                object? value = cmd.ExecuteScalar();
                if (value == null || value == DBNull.Value) throw new InvalidOperationException("An ordered product no longer exists.");
                var line = new ReceiptOrderLine { OrderItem = item, PreviouslyAccepted = sums.GetValueOrDefault(item.PurchaseOrderItemId), TracksExpiry = Convert.ToBoolean(value) };
                if (line.Remaining < 0) throw new InvalidOperationException("Existing receipt quantities exceed the order. Contact the Manager.");
                lines.Add(line);
            }
            return lines;
        }
        public List<GoodsReceivedNote> GetNotes(User user)
        {
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.ReadCommitted); CheckAccess(user, false, con, tx);
            var list = new List<GoodsReceivedNote>();
            using (var cmd = Command(con, tx, HeaderQuery + " ORDER BY g.grn_id DESC"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) list.Add(ReadHeader(r));
            tx.Commit(); return list;
        }
        public List<PurchaseOrder> GetOpenOrders(User user)
        {
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.ReadCommitted); CheckAccess(user, false, con, tx);
            var result = orders.GetOrders("", null, null, con, tx).Where(x => GoodsReceivingRules.CanReceive(x.Status)).ToList();
            tx.Commit(); return result;
        }
        public GoodsReceivedNote GetNote(User user, int id)
        {
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.RepeatableRead); CheckAccess(user, false, con, tx);
            var note = ReadNote(id, con, tx); tx.Commit(); return note;
        }
        public List<ReceiptOrderLine> GetOrderLines(User user, int poId)
        {
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.RepeatableRead); CheckAccess(user, false, con, tx);
            var result = ReadLines(RequireOrder(poId, false, con, tx), con, tx); tx.Commit(); return result;
        }
        private static void RequireUnchangedDraft(User user, GoodsReceivedNote original, GoodsReceivedNote current)
        {
            if (original.PurchaseOrderId != current.PurchaseOrderId || original.Revision != current.Revision || !GoodsReceivingRules.CanEdit(user.Role, user.UserId, current))
                throw new InvalidOperationException("GRN changed or is not editable by you. Refresh and try again.");
        }
        public GoodsReceivedNote Save(User user, GoodsReceivedNote draft, bool confirm, bool acceptVariance)
        {
            ArgumentNullException.ThrowIfNull(draft);
            if (draft.GrnId < 0 || draft.PurchaseOrderId <= 0) throw new InvalidOperationException("Invalid receipt or purchase order.");
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.ReadCommitted); CheckAccess(user, true, con, tx);
            PurchaseOrder order = RequireOrder(draft.PurchaseOrderId, true, con, tx);
            if (!GoodsReceivingRules.CanReceive(order.Status)) throw new InvalidOperationException("Only Ordered or Partially Received orders can receive goods.");
            if (draft.GrnId > 0) RequireUnchangedDraft(user, draft, ReadNote(draft.GrnId, con, tx));
            // Lock relevant products before reading their current expiry policy; a product edit
            // cannot change the policy halfway through a confirmation.
            foreach (int product in order.Items.Select(x => x.ProductId).Distinct().OrderBy(x => x))
            {
                using var cmd = Command(con, tx, "SELECT product_id FROM products WHERE product_id=@id FOR UPDATE", ("@id", product));
                if (cmd.ExecuteScalar() == null) throw new InvalidOperationException("Product no longer exists.");
            }
            var lines = ReadLines(order, con, tx);
            GoodsReceivingRules.ValidateHeader(draft, order.OrderDate, DateTime.Today);
            decimal total = GoodsReceivingRules.ValidateItems(draft, lines, DateTime.Today, confirm);
            if (confirm) GoodsReceivingRules.RequireConfirmationRole(user.Role, draft, acceptVariance);
            using (var check = Command(con, tx, "SELECT COUNT(*) FROM goods_received_notes WHERE purchase_order_id=@po AND delivery_reference=@ref AND grn_id<>@id", ("@po", order.PurchaseOrderId), ("@ref", draft.DeliveryReference.Trim()), ("@id", draft.GrnId)))
                if (Convert.ToInt32(check.ExecuteScalar()) > 0) throw new InvalidOperationException("This delivery reference is already recorded for this order. Open the existing GRN.");
            int id = draft.GrnId;
            if (id == 0)
            {
                id = Insert(con, tx, @"INSERT INTO goods_received_notes(purchase_order_id,delivery_reference,invoice_number,received_date,notes,accepted_total,credit_days_snapshot,created_by)
                    VALUES(@po,@ref,@invoice,@date,@notes,@total,@credit,@user)", ("@po", order.PurchaseOrderId), ("@ref", draft.DeliveryReference.Trim()), ("@invoice", Clean(draft.InvoiceNumber)), ("@date", draft.ReceivedDate.Date), ("@notes", Clean(draft.Notes)), ("@total", total), ("@credit", order.CreditDays), ("@user", user.UserId));
                Execute(con, tx, "UPDATE goods_received_notes SET grn_number=@num WHERE grn_id=@id", ("@num", $"GRN-{DateTime.Today:yyyy}-{id:D8}"), ("@id", id));
            }
            else
            {
                if (Execute(con, tx, @"UPDATE goods_received_notes SET delivery_reference=@ref,invoice_number=@invoice,received_date=@date,notes=@notes,accepted_total=@total,revision=revision+1
                    WHERE grn_id=@id AND status='Draft' AND revision=@revision", ("@ref", draft.DeliveryReference.Trim()), ("@invoice", Clean(draft.InvoiceNumber)), ("@date", draft.ReceivedDate.Date), ("@notes", Clean(draft.Notes)), ("@total", total), ("@id", id), ("@revision", draft.Revision)) != 1) throw new InvalidOperationException("GRN changed. Refresh.");
                Execute(con, tx, "DELETE FROM grn_items WHERE grn_id=@id", ("@id", id));
            }
            foreach (var row in draft.Items)
            {
                int lineId = Insert(con, tx, @"INSERT INTO grn_items(grn_id,purchase_order_item_id,product_id,received_base_quantity,rejected_base_quantity,accepted_base_quantity,actual_purchase_cost,actual_unit_cost,line_total,supplier_batch_number,expiry_date,rejection_reason,price_change_reason)
                    VALUES(@grn,@item,@product,@received,@rejected,@accepted,@cost,@unit,@total,@batch,@expiry,@rejectreason,@pricereason)",
                    ("@grn", id), ("@item", row.PurchaseOrderItemId), ("@product", row.ProductId), ("@received", row.ReceivedQuantity), ("@rejected", row.RejectedQuantity), ("@accepted", row.AcceptedQuantity), ("@cost", row.ActualPurchaseCost), ("@unit", row.ActualUnitCost), ("@total", row.LineTotal), ("@batch", Clean(row.SupplierBatchNumber)), ("@expiry", row.ExpiryDate?.Date), ("@rejectreason", Clean(row.RejectionReason)), ("@pricereason", Clean(row.PriceChangeReason)));
                if (!confirm || row.AcceptedQuantity == 0) continue;
                int batch = Insert(con, tx, @"INSERT INTO stock_batches(grn_item_id,product_id,supplier_batch_number,expiry_date,received_date,initial_quantity,actual_unit_cost,acquisition_total)
                    VALUES(@item,@product,@batch,@expiry,@date,@qty,@cost,@total)", ("@item", lineId), ("@product", row.ProductId), ("@batch", Clean(row.SupplierBatchNumber)), ("@expiry", row.ExpiryDate?.Date), ("@date", draft.ReceivedDate.Date), ("@qty", row.AcceptedQuantity), ("@cost", row.ActualUnitCost), ("@total", row.LineTotal));
                Execute(con, tx, "INSERT INTO warehouse_stock(batch_id,quantity) VALUES(@batch,@qty)", ("@batch", batch), ("@qty", row.AcceptedQuantity));
                Execute(con, tx, @"INSERT INTO stock_movements(batch_id,movement_type,quantity,reference_type,reference_id,created_by)
                    VALUES(@batch,'Receipt',@qty,'GRN',@grn,@user)", ("@batch", batch), ("@qty", row.AcceptedQuantity), ("@grn", id), ("@user", user.UserId));
            }
            if (confirm)
            {
                if (Execute(con, tx, "UPDATE goods_received_notes SET status='Completed',confirmed_by=@user,confirmed_at=NOW(),revision=revision+1 WHERE grn_id=@id AND status='Draft'", ("@user", user.UserId), ("@id", id)) != 1) throw new InvalidOperationException("GRN already confirmed or cancelled.");
                PurchaseOrderStatus target = GoodsReceivingRules.StatusAfterReceipt(lines, draft.Items);
                if (target != order.Status) orders.ChangeApprovalStatus(order.PurchaseOrderId, order.Status, target, con, tx);
                string reason;
                // Use the saved number for drafts created in a previous year.
                using (var cmd = Command(con, tx, "SELECT grn_number FROM goods_received_notes WHERE grn_id=@id", ("@id", id)))
                    reason = $"{cmd.ExecuteScalar()} confirmed. Accepted value Rs. {total:N2}.";
                if (GoodsReceivingRules.HasVariance(draft.Items)) reason += " Manager accepted purchase price variance.";
                if (draft.Items.All(x => x.AcceptedQuantity == 0)) reason += " All goods rejected; no stock added.";
                orders.AddHistory(order.PurchaseOrderId, "GRN Confirmed", order.Status, target, user.UserId, reason, con, tx);
            }
            GoodsReceivedNote saved = ReadNote(id, con, tx); tx.Commit(); return saved;
        }
        public void CancelDraft(User user, GoodsReceivedNote original, string reason)
        {
            GoodsReceivingRules.CheckText(reason, 500, "Cancellation reason", true);
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.ReadCommitted); CheckAccess(user, true, con, tx);
            RequireOrder(original.PurchaseOrderId, true, con, tx);
            RequireUnchangedDraft(user, original, ReadNote(original.GrnId, con, tx));
            if (Execute(con, tx, @"UPDATE goods_received_notes SET status='Cancelled',cancelled_by=@user,cancelled_at=NOW(),cancellation_reason=@reason,revision=revision+1
                WHERE grn_id=@id AND status='Draft' AND revision=@revision", ("@user", user.UserId), ("@reason", reason.Trim()), ("@id", original.GrnId), ("@revision", original.Revision)) != 1) throw new InvalidOperationException("GRN changed. Refresh.");
            tx.Commit();
        }
        public void CloseRemainingOrder(User user, int poId, string reason)
        {
            GoodsReceivingRules.CheckText(reason, 500, "Closure reason", true);
            using var con = DatabaseConnection.GetConnection(); con.Open();
            using var tx = con.BeginTransaction(IsolationLevel.ReadCommitted); CheckAccess(user, true, con, tx);
            if (user.Role != "Manager") throw new InvalidOperationException("Only a Manager may close the remaining order.");
            var order = RequireOrder(poId, true, con, tx); var lines = ReadLines(order, con, tx);
            if (order.Status != PurchaseOrderStatus.PartiallyReceived || !lines.Any(x => x.PreviouslyAccepted > 0) || !lines.Any(x => x.Remaining > 0)) throw new InvalidOperationException("Only a partially received order with remaining goods can be closed.");
            using (var cmd = Command(con, tx, "SELECT COUNT(*) FROM goods_received_notes WHERE purchase_order_id=@id AND status='Draft'", ("@id", poId)))
                if (Convert.ToInt32(cmd.ExecuteScalar()) > 0) throw new InvalidOperationException("Complete or cancel all draft GRNs for this order before closing it.");
            if (Execute(con, tx, "UPDATE purchase_orders SET status='Closed',closed_by=@user,closed_at=NOW(),closure_reason=@reason WHERE purchase_order_id=@id AND status='Partially Received'", ("@user", user.UserId), ("@reason", reason.Trim()), ("@id", poId)) != 1) throw new InvalidOperationException("Order changed. Refresh.");
            orders.AddHistory(poId, "Closed", order.Status, PurchaseOrderStatus.Closed, user.UserId, reason.Trim(), con, tx); tx.Commit();
        }
    }
}
