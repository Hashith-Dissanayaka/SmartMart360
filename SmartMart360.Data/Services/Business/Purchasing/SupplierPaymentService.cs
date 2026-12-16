using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Services.Business.Purchasing
{
    public class SupplierPaymentService
    {
        private const string ReceiptQuery = @"SELECT g.grn_id,g.grn_number,g.received_date,g.credit_days_snapshot,g.accepted_total,
            COALESCE(g.invoice_number,'') invoice_number,p.supplier_id,p.supplier_name_snapshot,p.po_number
            FROM goods_received_notes g JOIN purchase_orders p ON p.purchase_order_id=g.purchase_order_id
            WHERE g.status='Completed' AND g.accepted_total>0
            AND NOT EXISTS(SELECT 1 FROM supplier_invoice_grns l WHERE l.grn_id=g.grn_id)";
        private static MySqlCommand Cmd(MySqlConnection c, MySqlTransaction t, string sql, params (string, object)[] parameters)
        {
            var command = new MySqlCommand(sql, c, t);
            foreach (var p in parameters) command.Parameters.AddWithValue(p.Item1, p.Item2);
            return command;
        }
        private static void Access(User user, MySqlConnection c, MySqlTransaction t, bool write)
        {
            if (user == null || !user.IsActive || user.UserId <= 0 || !SupplierPaymentRules.CanAccess(user.Role))
                throw new InvalidOperationException("Manager access required.");
            using var command = Cmd(c, t, "SELECT role,is_active FROM users WHERE user_id=@id" + (write ? " FOR UPDATE" : ""), ("@id", user.UserId));
            using var r = command.ExecuteReader();
            if (!r.Read() || !r.GetBoolean("is_active") || r.GetString("role") != "Manager")
                throw new InvalidOperationException("Account permissions changed. Sign in again.");
        }
        private static BillableReceipt ReadReceipt(MySqlDataReader r) => new()
        {
            GrnId = r.GetInt32("grn_id"),
            GrnNumber = r.GetString("grn_number"),
            SupplierId = r.GetInt32("supplier_id"),
            SupplierName = r.GetString("supplier_name_snapshot"),
            PoNumber = r.GetString("po_number"),
            InvoiceReference = r.GetString("invoice_number"),
            ReceivedDate = r.GetDateTime("received_date"),
            CreditDays = r.GetInt32("credit_days_snapshot"),
            AcceptedTotal = r.GetDecimal("accepted_total")
        };
        public SupplierPaymentSnapshot Load(User user)
        {
            using var c = DatabaseConnection.GetConnection(); c.Open();
            using var t = c.BeginTransaction(IsolationLevel.RepeatableRead); Access(user, c, t, false);
            var result = new SupplierPaymentSnapshot();
            using (var cmd = Cmd(c, t, ReceiptQuery + " ORDER BY p.supplier_name_snapshot,g.grn_id"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) result.Receipts.Add(ReadReceipt(r));
            using (var cmd = Cmd(c, t, @"SELECT i.*,COALESCE(p.paid,0) paid FROM supplier_invoices i
                LEFT JOIN (SELECT invoice_id,SUM(amount) paid FROM supplier_payments GROUP BY invoice_id) p ON p.invoice_id=i.invoice_id
                ORDER BY i.invoice_id DESC"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) result.Invoices.Add(new SupplierInvoice
            {
                InvoiceId = r.GetInt32("invoice_id"),
                SupplierName = r.GetString("supplier_name_snapshot"),
                InvoiceNumber = r.GetString("invoice_number"),
                InvoiceDate = r.GetDateTime("invoice_date"),
                DueDate = r.GetDateTime("due_date"),
                CreditDays = r.GetInt32("credit_days_snapshot"),
                InvoiceTotal = r.GetDecimal("invoice_total"),
                PaidTotal = r.GetDecimal("paid")
            });
            var byId = result.Invoices.ToDictionary(i => i.InvoiceId);
            using (var cmd = Cmd(c, t, @"SELECT l.invoice_id,g.grn_number FROM supplier_invoice_grns l JOIN goods_received_notes g ON g.grn_id=l.grn_id ORDER BY l.grn_id"))
            using (var r = cmd.ExecuteReader()) while (r.Read())
            {
                var i = byId[r.GetInt32("invoice_id")];
                i.GrnNumbers += (i.GrnNumbers.Length > 0 ? ", " : "") + r.GetString("grn_number");
            }
            using (var cmd = Cmd(c, t, @"SELECT p.*,u.full_name FROM supplier_payments p JOIN users u ON u.user_id=p.created_by ORDER BY p.payment_id DESC"))
            using (var r = cmd.ExecuteReader()) while (r.Read()) result.Payments.Add(new SupplierPayment
            {
                InvoiceId = r.GetInt32("invoice_id"),
                Reference = r.GetString("payment_reference"),
                PaymentDate = r.GetDateTime("payment_date"),
                Method = r.GetString("payment_method"),
                Amount = r.GetDecimal("amount"),
                RecordedBy = r.GetString("full_name")
            });
            t.Commit(); return result;
        }
        public void RegisterInvoice(User user, int[] ids, string reference, DateTime date, decimal total)
        {
            reference = SupplierPaymentRules.Reference(reference);
            if (ids.Length == 0 || ids.Distinct().Count() != ids.Length) throw new InvalidOperationException("Select distinct completed GRNs.");
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                Access(user, c, t, true);
                var receipts = new List<BillableReceipt>();
                foreach (int id in ids.OrderBy(x => x))
                {
                    // Lock the GRN itself first; committed receipts are immutable.
                    using (var lockCmd = Cmd(c, t, "SELECT grn_id FROM goods_received_notes WHERE grn_id=@id FOR UPDATE", ("@id", id)))
                        if (lockCmd.ExecuteScalar() == null) throw new InvalidOperationException("GRN no longer exists.");
                    using var cmd = Cmd(c, t, ReceiptQuery + " AND g.grn_id=@id", ("@id", id));
                    using var r = cmd.ExecuteReader();
                    if (!r.Read()) throw new InvalidOperationException("A selected GRN is no longer available. Refresh the list.");
                    receipts.Add(ReadReceipt(r));
                }
                DateTime due = SupplierPaymentRules.ValidateInvoice(receipts, reference, date, total, DateTime.Today);
                // Do not register an invoice while leaving other known completed receipts for it unlinked.
                var selectedIds = ids.ToHashSet();
                using (var cmd = Cmd(c, t, ReceiptQuery + " AND p.supplier_id=@supplier AND TRIM(g.invoice_number)=@ref",
                    ("@supplier", receipts[0].SupplierId), ("@ref", reference)))
                using (var r = cmd.ExecuteReader()) while (r.Read())
                    if (!selectedIds.Contains(r.GetInt32("grn_id")))
                        throw new InvalidOperationException("Select every completed GRN with this supplier invoice reference before registration.");
                int invoiceId;
                using (var cmd = Cmd(c, t, @"INSERT INTO supplier_invoices(supplier_id,supplier_name_snapshot,invoice_number,invoice_date,credit_days_snapshot,due_date,invoice_total,created_by)
                    VALUES(@supplier,@name,@ref,@date,@credit,@due,@total,@user)", ("@supplier", receipts[0].SupplierId), ("@name", receipts[0].SupplierName),
                    ("@ref", reference), ("@date", date.Date), ("@credit", receipts[0].CreditDays), ("@due", due), ("@total", total), ("@user", user.UserId)))
                { cmd.ExecuteNonQuery(); invoiceId = checked((int)cmd.LastInsertedId); }
                foreach (var receipt in receipts)
                {
                    using var cmd = Cmd(c, t, "INSERT INTO supplier_invoice_grns(grn_id,invoice_id) VALUES(@grn,@invoice)", ("@grn", receipt.GrnId), ("@invoice", invoiceId)); cmd.ExecuteNonQuery();
                }
                t.Commit();
            }
            catch (MySqlException ex) when (ex.Number == 1062) { throw new InvalidOperationException("Invoice number already exists for this supplier, or a GRN is already linked. Refresh and verify.", ex); }
        }
        public void RecordPayment(User user, int invoiceId, decimal amount, string reference, string method, DateTime date)
        {
            reference = SupplierPaymentRules.Reference(reference);
            using var c = DatabaseConnection.GetConnection(); c.Open(); using var t = c.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                Access(user, c, t, true);
                var invoice = new SupplierInvoice { InvoiceId = invoiceId };
                // Lock the invoice before reading the paid total. Concurrent payments serialize.
                using (var cmd = Cmd(c, t, "SELECT invoice_total,invoice_date FROM supplier_invoices WHERE invoice_id=@id FOR UPDATE", ("@id", invoiceId)))
                using (var r = cmd.ExecuteReader())
                { if (!r.Read()) throw new InvalidOperationException("Invoice not found."); invoice.InvoiceTotal = r.GetDecimal("invoice_total"); invoice.InvoiceDate = r.GetDateTime("invoice_date"); }
                using (var cmd = Cmd(c, t, "SELECT COALESCE(SUM(amount),0) FROM supplier_payments WHERE invoice_id=@id", ("@id", invoiceId)))
                    invoice.PaidTotal = Convert.ToDecimal(cmd.ExecuteScalar());
                SupplierPaymentRules.ValidatePayment(invoice, amount, reference, method, date, DateTime.Today);
                using (var cmd = Cmd(c, t, @"INSERT INTO supplier_payments(invoice_id,payment_reference,payment_date,payment_method,amount,created_by)
                    VALUES(@id,@ref,@date,@method,@amount,@user)", ("@id", invoiceId), ("@ref", reference), ("@date", date.Date), ("@method", method), ("@amount", amount), ("@user", user.UserId))) cmd.ExecuteNonQuery();
                t.Commit();
            }
            catch (MySqlException ex) when (ex.Number == 1062) { throw new InvalidOperationException("This payment reference is already recorded for the invoice. Refresh before retrying.", ex); }
        }
    }
}
