using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Analytics;
using SmartMart360.Data.Database;
namespace SmartMart360.Data.Services.Business.Analytics
{
    public sealed class ManagerDashboardService
    {
        // Read-only, consistent snapshot from operational tables. No demo tables or writes.
        private const string Stock = @"WITH locations AS (
            SELECT w.batch_id,NULL AS rack_id,w.quantity,1 AS location_active FROM warehouse_stock w WHERE w.quantity>0
            UNION ALL
            SELECT r.batch_id,r.rack_id,r.quantity,(k.is_active=1 AND k.product_id=b.product_id) FROM rack_stock r JOIN smart_racks k ON k.rack_id=r.rack_id JOIN stock_batches b ON b.batch_id=r.batch_id WHERE r.quantity>0
        ), states AS (
            SELECT l.*,b.product_id,b.actual_unit_cost,b.received_date,b.expiry_date,b.supplier_batch_number,
            COALESCE((SELECT e.action_type='Recall' FROM stock_control_events e WHERE e.batch_id=b.batch_id AND e.action_type IN ('Recall','Release recall') ORDER BY e.event_id DESC LIMIT 1),0) AS recalled,
            COALESCE((p.is_active=1 AND u.is_active=1 AND g.status='Completed' AND l.location_active=1 AND (b.expiry_date>@asof OR (b.expiry_date IS NULL AND p.tracks_expiry=0))),0) AS eligible
            FROM locations l JOIN stock_batches b ON b.batch_id=l.batch_id JOIN products p ON p.product_id=b.product_id JOIN units u ON u.unit_id=p.base_unit_id JOIN grn_items i ON i.grn_item_id=b.grn_item_id JOIN goods_received_notes g ON g.grn_id=i.grn_id
        ) ";
        public ManagerDashboardSnapshot LoadLive(User user)
        {
            if (user == null || !user.IsActive || user.Role != "Manager") throw new InvalidOperationException("Manager access required.");
            using var c = DatabaseConnection.GetConnection(); c.Open();
            using var t = c.BeginTransaction(IsolationLevel.RepeatableRead);
            using (var cmd = new MySqlCommand("SELECT role,is_active FROM users WHERE user_id=@id", c, t))
            {
                cmd.Parameters.AddWithValue("@id", user.UserId);
                using var r = cmd.ExecuteReader();
                if (!r.Read() || r.GetString(0) != "Manager" || !r.GetBoolean(1)) throw new InvalidOperationException("Manager permission changed. Sign in again.");
            }
            DateTime date;
            using (var cmd = new MySqlCommand("SELECT CURRENT_DATE()", c, t)) date = Convert.ToDateTime(cmd.ExecuteScalar()).Date;
            DateTime from = date.AddDays(-29), until = date.AddDays(1);
            void Read(string sql, Action<MySqlDataReader> row)
            {
                using var cmd = new MySqlCommand(sql, c, t);
                cmd.Parameters.AddWithValue("@asof", date); cmd.Parameters.AddWithValue("@from", from); cmd.Parameters.AddWithValue("@until", until);
                using var r = cmd.ExecuteReader(); while (r.Read()) row(r);
            }
            decimal outstanding = 0, overdue = 0, shortage = 0, overage = 0; int pending = 0, open = 0, reviews = 0;
            Read(@"SELECT COALESCE(SUM(balance),0),COALESCE(SUM(CASE WHEN due_date<@asof THEN balance ELSE 0 END),0) FROM (
              SELECT i.due_date,GREATEST(i.invoice_total-COALESCE(p.paid,0),0) balance FROM supplier_invoices i
              LEFT JOIN (SELECT invoice_id,SUM(amount) paid FROM supplier_payments WHERE payment_date<=@asof GROUP BY invoice_id) p ON p.invoice_id=i.invoice_id WHERE i.invoice_date<=@asof
            ) b", r => { outstanding = r.GetDecimal(0); overdue = r.GetDecimal(1); });
            Read("SELECT COUNT(*) FROM purchase_orders WHERE status IN ('Pending Approval','Ordered','Partially Received')", r => pending = r.GetInt32(0));
            Read("SELECT COUNT(*) FROM pos_shifts h WHERE h.closed_at IS NULL AND NOT EXISTS(SELECT 1 FROM pos_shift_cash_counts a WHERE a.shift_id=h.shift_id AND a.status='Pending')", r => open = r.GetInt32(0));
            Read("SELECT COUNT(*),COALESCE(SUM(GREATEST(expected_cash-counted_cash,0)),0),COALESCE(SUM(GREATEST(counted_cash-expected_cash,0)),0) FROM pos_shift_cash_counts WHERE status='Pending'", r => { reviews = r.GetInt32(0); shortage = r.GetDecimal(1); overage = r.GetDecimal(2); });
            var s = new ManagerDashboardSnapshot { Summary = new DashboardSummary(date, outstanding, overdue, pending, open, reviews, shortage, overage) };
            // Daily sales, refunds and actual allocation costs are independently aggregated; no fan-out.
            var days = Enumerable.Range(0, 30).Select(n => from.AddDays(n)).ToDictionary(d => d, d => new DashboardDay(d, 0, 0, 0, 0, 0, 0, 0, 0, 0));
            Read(@"SELECT DATE(sold_at),SUM(CASE WHEN payment_method='Cash' THEN total ELSE 0 END),SUM(CASE WHEN payment_method='Card' THEN total ELSE 0 END),COUNT(*) FROM sales WHERE sold_at>=@from AND sold_at<@until GROUP BY DATE(sold_at)", r => { var d = r.GetDateTime(0); days[d] = days[d] with { CashSales = r.GetDecimal(1), CardSales = r.GetDecimal(2), Transactions = r.GetInt32(3) }; });
            Read(@"SELECT DATE(refunded_at),SUM(CASE WHEN payment_method='Cash' THEN refund_amount ELSE 0 END),SUM(CASE WHEN payment_method='Card' THEN refund_amount ELSE 0 END) FROM pos_refunds WHERE refunded_at>=@from AND refunded_at<@until GROUP BY DATE(refunded_at)", r => { var d = r.GetDateTime(0); days[d] = days[d] with { CashRefunds = r.GetDecimal(1), CardRefunds = r.GetDecimal(2) }; });
            Read(@"SELECT DATE(s.sold_at),SUM(a.quantity*a.unit_cost) FROM sales s JOIN sale_items i ON i.sale_id=s.sale_id JOIN sale_allocations a ON a.sale_item_id=i.sale_item_id WHERE s.sold_at>=@from AND s.sold_at<@until GROUP BY DATE(s.sold_at)", r => { var d = r.GetDateTime(0); days[d] = days[d] with { Cost = r.GetDecimal(1) }; });
            // Fail instead of claiming profit when checkout allocation history is incomplete.
            Read(@"SELECT COUNT(*) FROM sales s LEFT JOIN (SELECT sale_id,SUM(line_total) gross FROM sale_items GROUP BY sale_id) i ON i.sale_id=s.sale_id WHERE s.sold_at>=@from AND s.sold_at<@until AND COALESCE(i.gross,0)<>s.subtotal", r => { if (r.GetInt64(0) > 0) throw new InvalidOperationException("Sale header and line amounts do not reconcile. Check POS history before reporting revenue."); });
            Read(@"SELECT COUNT(*) FROM sale_items i JOIN sales s ON s.sale_id=i.sale_id LEFT JOIN (SELECT sale_item_id,SUM(quantity) qty FROM sale_allocations GROUP BY sale_item_id) a ON a.sale_item_id=i.sale_item_id WHERE s.sold_at>=@from AND s.sold_at<@until AND COALESCE(a.qty,0)<>i.quantity", r => { if (r.GetInt64(0) > 0) throw new InvalidOperationException("Sale allocation quantities do not reconcile. Check POS history before reporting profit."); });
            Read("SELECT expense_date,SUM(amount) FROM expenses WHERE status='Active' AND expense_date>=@from AND expense_date<@until GROUP BY expense_date", r => { var d = r.GetDateTime(0); days[d] = days[d] with { Expenses = r.GetDecimal(1) }; });
            Read("SELECT DATE(confirmed_at),SUM(accepted_total) FROM goods_received_notes WHERE status='Completed' AND confirmed_at>=@from AND confirmed_at<@until GROUP BY DATE(confirmed_at)", r => { var d = r.GetDateTime(0); days[d] = days[d] with { Purchases = r.GetDecimal(1) }; });
            Read("SELECT payment_date,SUM(amount) FROM supplier_payments WHERE payment_date>=@from AND payment_date<@until GROUP BY payment_date", r => { var d = r.GetDateTime(0); days[d] = days[d] with { SupplierPaid = r.GetDecimal(1) }; });
            s.Days.AddRange(days.Values.OrderBy(d => d.Date));
            Read(Stock + @", totals AS (SELECT product_id,SUM(CASE WHEN rack_id IS NULL THEN quantity ELSE 0 END) warehouse,SUM(CASE WHEN rack_id IS NOT NULL THEN quantity ELSE 0 END) rack,SUM(CASE WHEN recalled=1 OR eligible=0 THEN quantity ELSE 0 END) restricted,SUM(quantity*actual_unit_cost) stock_value,MAX(received_date) recent_receipt FROM states GROUP BY product_id),
              last_sales AS (SELECT i.product_id,MAX(s.sold_at) last_sale FROM sale_items i JOIN sales s ON s.sale_id=i.sale_id WHERE s.sold_at<@until GROUP BY i.product_id)
              SELECT p.product_id,p.product_name,c.category_name,u.unit_symbol,COALESCE(t.warehouse,0),COALESCE(t.rack,0),COALESCE(t.restricted,0),COALESCE(t.stock_value,0),p.minimum_stock_level,l.last_sale,(p.is_active=1 AND u.is_active=1),t.recent_receipt
              FROM products p JOIN categories c ON c.category_id=p.category_id JOIN units u ON u.unit_id=p.base_unit_id LEFT JOIN totals t ON t.product_id=p.product_id LEFT JOIN last_sales l ON l.product_id=p.product_id ORDER BY p.product_id",
              r => s.Products.Add(new DashboardProduct(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), 0, r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetDateTime(9)) { ExactStockValue = r.GetDecimal(7), Active = r.GetBoolean(10), LastReceipt = r.IsDBNull(11) ? null : r.GetDateTime(11) }));
            // Allocate bill-level discount by cumulative rounded shares, so all item amounts sum to the receipt total.
            Read(@"WITH sale_lines_cte AS (SELECT DATE(s.sold_at) d,i.product_id,i.quantity,i.line_total,s.subtotal,s.total,
              SUM(i.line_total) OVER(PARTITION BY i.sale_id ORDER BY i.sale_item_id ROWS UNBOUNDED PRECEDING) running_total
              FROM sale_items i JOIN sales s ON s.sale_id=i.sale_id WHERE s.sold_at>=@from AND s.sold_at<@until),
              product_events_cte AS (SELECT d,product_id,quantity,ROUND(running_total*total/subtotal,2)-ROUND((running_total-line_total)*total/subtotal,2) net FROM sale_lines_cte
              UNION ALL SELECT DATE(r.refunded_at),i.product_id,0,-r.refund_amount FROM pos_refunds r JOIN sale_items i ON i.sale_item_id=r.sale_item_id WHERE r.refunded_at>=@from AND r.refunded_at<@until)
              SELECT d,product_id,SUM(quantity),SUM(net) FROM product_events_cte GROUP BY d,product_id", r => s.ProductDays.Add(new DashboardProductDay(r.GetDateTime(0), r.GetInt32(1), r.GetDecimal(2), r.GetDecimal(3))));
            Read(Stock + @", rack_totals AS (SELECT rack_id,SUM(quantity) qty,SUM(CASE WHEN recalled=1 OR eligible=0 THEN quantity ELSE 0 END) restricted FROM states WHERE rack_id IS NOT NULL GROUP BY rack_id)
              SELECT k.rack_code,k.product_id,k.capacity,COALESCE(t.qty,0),COALESCE(t.restricted,0),k.refill_level,(k.is_active=1 AND p.is_active=1 AND u.is_active=1) FROM smart_racks k JOIN products p ON p.product_id=k.product_id JOIN units u ON u.unit_id=p.base_unit_id LEFT JOIN rack_totals t ON t.rack_id=k.rack_id ORDER BY k.rack_code", r => s.Racks.Add(new DashboardRack(r.GetString(0), r.GetInt32(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4), r.GetDecimal(5)) { Active = r.GetBoolean(6) }));
            Read(Stock + @" SELECT CONCAT('B-',batch_id,CASE WHEN supplier_batch_number IS NULL THEN '' ELSE CONCAT(' / ',supplier_batch_number) END),product_id,expiry_date,SUM(quantity),MAX(recalled) FROM states WHERE expiry_date IS NOT NULL OR recalled=1 GROUP BY batch_id,supplier_batch_number,product_id,expiry_date ORDER BY expiry_date IS NULL,expiry_date", r => s.Expiry.Add(new DashboardExpiry(r.GetString(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetDateTime(2), r.GetDecimal(3), r.GetBoolean(4))));
            // Normalize text in every UNION arm before MySQL resolves result collations.
            Read(@"SELECT occurred,reference_no,kind,actor,amount,record_status FROM (
              SELECT sold_at occurred,
                CONVERT(sale_number USING utf8mb4) COLLATE utf8mb4_unicode_ci AS reference_no,
                CONVERT('Sale' USING utf8mb4) COLLATE utf8mb4_unicode_ci AS kind,
                CONVERT(cashier_name USING utf8mb4) COLLATE utf8mb4_unicode_ci AS actor,
                total AS amount,
                CONVERT('Completed' USING utf8mb4) COLLATE utf8mb4_unicode_ci AS record_status
                FROM sales
              UNION ALL SELECT r.refunded_at,
                CONVERT(r.refund_number USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT('Refund' USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT(u.full_name USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                r.refund_amount,
                CONVERT('Recorded' USING utf8mb4) COLLATE utf8mb4_unicode_ci
                FROM pos_refunds r JOIN users u ON u.user_id=r.manager_id
              UNION ALL SELECT g.confirmed_at,
                CONVERT(COALESCE(g.grn_number,CONCAT('GRN-',g.grn_id)) USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT('Goods received' USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT(u.full_name USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                g.accepted_total,
                CONVERT(g.status USING utf8mb4) COLLATE utf8mb4_unicode_ci
                FROM goods_received_notes g JOIN users u ON u.user_id=g.confirmed_by WHERE g.status='Completed'
              UNION ALL SELECT p.created_at,
                CONVERT(p.payment_reference USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT('Supplier payment' USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT(u.full_name USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                p.amount,
                CONVERT('Recorded' USING utf8mb4) COLLATE utf8mb4_unicode_ci
                FROM supplier_payments p JOIN users u ON u.user_id=p.created_by
              UNION ALL SELECT e.created_at,
                CONVERT(e.expense_number USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT('Expense' USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                CONVERT(u.full_name USING utf8mb4) COLLATE utf8mb4_unicode_ci,
                e.amount,
                CONVERT(e.status USING utf8mb4) COLLATE utf8mb4_unicode_ci
                FROM expenses e JOIN users u ON u.user_id=e.created_by WHERE e.status='Active'
              ) activity WHERE occurred<@until ORDER BY occurred DESC,reference_no DESC LIMIT 8", r => s.Activity.Add(new DashboardActivity(r.GetDateTime(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetString(5))));
            t.Commit(); return s;
        }
    }
}
