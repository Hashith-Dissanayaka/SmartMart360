using System;
using System.Collections.Generic;
using System.Linq;
namespace SmartMart360.Core.Models.Business.Sales
{
    public class PosProduct
    {
        public int ProductId { get; set; }
        public string Name { get; set; } = "";
        public string Barcode { get; set; } = "";
        public string Unit { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public decimal Price { get; set; }
        public decimal Available { get; set; }
    }
    public class PosLine
    {
        public int ProductId { get; set; }
        public string Name { get; set; } = "";
        public string Barcode { get; set; } = "";
        public string Unit { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public decimal Quantity { get; set; }
        public decimal Price { get; set; }
        public decimal Total => decimal.Round(Quantity * Price, 2, MidpointRounding.AwayFromZero);
    }
    public class SaleReceipt
    {
        public int SaleId { get; set; }
        public string Number { get; set; } = "";
        public string Cashier { get; set; } = "";
        public DateTime Date { get; set; }
        public decimal Subtotal { get; set; }
        public decimal Discount { get; set; }
        public decimal Total { get; set; }
        public string Method { get; set; } = "";
        public decimal Paid { get; set; }
        public decimal Change { get; set; }
        public string Reference { get; set; } = "";
        public List<PosLine> Lines { get; } = new();
    }
    public class HeldBill
    {
        public string Number { get; set; } = "";
        public string Label { get; set; } = "";
        public DateTime Updated { get; set; }
        public int Revision { get; set; }
        public decimal Discount { get; set; }
        public List<PosLine> Lines { get; set; } = new();
        public decimal Total => Lines.Sum(x => x.Total) - Discount;
    }
    public class PosShift
    {
        public int Id { get; set; }
        public DateTime Opened { get; set; }
        public decimal Opening { get; set; }
        public decimal CashSales { get; set; }
        public decimal CardSales { get; set; }
        public decimal CashRefunds { get; set; }
        public decimal CardRefunds { get; set; }
        public decimal Expected => Opening + CashSales - CashRefunds;
        public string Cashier { get; set; } = "";
        public DateTime? Closed { get; set; }
        public decimal? Counted { get; set; }
        public bool PendingReview { get; set; }
    }
    public class ShiftCashReview
    {
        public int ShiftId { get; set; }
        public int SubmittedBy { get; set; }
        public string Cashier { get; set; } = "";
        public DateTime Submitted { get; set; }
        public decimal Counted { get; set; }
        public decimal Expected { get; set; }
        public decimal Variance => Counted - Expected;
        public string DifferenceType => Variance == 0 ? "Matched" : Variance < 0 ? "Shortage" : "Overage";
        public string ReviewStatus => Status == "AutoClosed" ? "Auto closed" : Status == "Pending" ? "Awaiting review" : Status == "Approved" ? "Manager approved" : Status == "ManagerSelfClosed" ? "Legacy self-close" : Status;
        public string Note { get; set; } = "";
        public string Status { get; set; } = "";
        public int[] Counts { get; set; } = Array.Empty<int>();
        public string Reviewer { get; set; } = "";
        public DateTime? Reviewed { get; set; }
        public string ReviewNote { get; set; } = "";
    }
    public class RefundLine
    {
        public int ItemId { get; set; }
        public string Name { get; set; } = "";
        public string Unit { get; set; } = "";
        public decimal Sold { get; set; }
        public decimal Returned { get; set; }
        public decimal Remaining => Sold - Returned;
    }
    public class RefundReceipt
    {
        public string Number { get; set; } = "";
        public decimal Amount { get; set; }
        public string Method { get; set; } = "";
    }
    public class PosAnalytics
    {
        public decimal[] HourlyRevenue { get; set; } = new decimal[24];
        public decimal[] HourlyRefunds { get; set; } = new decimal[24];
        public decimal Cash { get; set; }
        public decimal Card { get; set; }
        public decimal Refunds { get; set; }
        public int Bills { get; set; }
    }
}
