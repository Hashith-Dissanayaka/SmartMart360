using System;
using System.Collections.Generic;
using System.Linq;
namespace SmartMart360.Core.Models.Business.Analytics
{
    // Read-only operational dashboard DTOs.
    public sealed record DashboardDay(DateTime Date, decimal CashSales, decimal CardSales, decimal CashRefunds, decimal CardRefunds, decimal Cost, decimal Expenses, int Transactions, decimal Purchases, decimal SupplierPaid)
    {
        public decimal Sales => CashSales + CardSales;
        public decimal Refunds => CashRefunds + CardRefunds;
        public decimal Net => Sales - Refunds;
        public decimal GrossProfit => Net - Cost;
        public decimal OperatingResult => GrossProfit - Expenses;
    }
    public sealed record DashboardProduct(int Id, string Name, string Category, string Unit, decimal Warehouse, decimal Rack, decimal Restricted, decimal UnitCost, decimal ReorderLevel, DateTime? LastSale)
    {
        public decimal Physical => Warehouse + Rack;
        public decimal Usable => Math.Max(0, Physical - Restricted);
        public decimal? ExactStockValue { get; init; }
        public bool Active { get; init; } = true;
        public DateTime? LastReceipt { get; init; }
        public DateTime? InactivitySince => LastSale.HasValue && LastReceipt.HasValue ? (LastSale.Value > LastReceipt.Value ? LastSale : LastReceipt) : LastSale ?? LastReceipt;
        public decimal StockValue => ExactStockValue ?? Physical * UnitCost;
        public bool Low => Active && Usable <= ReorderLevel;
    }
    public sealed record DashboardProductDay(DateTime Date, int ProductId, decimal Quantity, decimal NetSales);
    public sealed record DashboardRack(string Code, int ProductId, decimal Capacity, decimal Physical, decimal Restricted, decimal RefillLevel)
    {
        public decimal Usable => Math.Max(0, Physical - Restricted);
        public double Fill => Capacity > 0 ? (double)(Physical / Capacity * 100) : 0;
        public bool Active { get; init; } = true;
        public string Status => Restricted > 0 ? "Restricted" : !Active ? "Inactive" : Physical == 0 ? "Empty" : Usable <= RefillLevel ? "Refill" : "Ready";
    }
    public sealed record DashboardExpiry(string Batch, int ProductId, DateTime? Expiry, decimal Quantity, bool Recalled);
    public sealed record DashboardActivity(DateTime Date, string Reference, string Type, string Actor, decimal Amount, string Status);
    public sealed record DashboardSummary(DateTime AsOf, decimal Outstanding, decimal Overdue, int PendingOrders, int OpenShifts, int PendingReviews, decimal Shortage, decimal Overage);
    public sealed class ManagerDashboardSnapshot
    {
        public DashboardSummary Summary { get; init; } = null!;
        public List<DashboardDay> Days { get; } = new();
        public List<DashboardProduct> Products { get; } = new();
        public List<DashboardProductDay> ProductDays { get; } = new();
        public List<DashboardRack> Racks { get; } = new();
        public List<DashboardExpiry> Expiry { get; } = new();
        public List<DashboardActivity> Activity { get; } = new();
        public IReadOnlyList<DashboardDay> Period(int days) => Days.Where(d => d.Date.Date >= Summary.AsOf.Date.AddDays(1 - days) && d.Date.Date <= Summary.AsOf.Date).OrderBy(d => d.Date).ToList();
    }
}
