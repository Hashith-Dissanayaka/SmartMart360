using System;
using Xunit;
using SmartMart360.Core.Models.Business.Analytics;
namespace SmartMart360.Tests.Business.Analytics
{
    public class ManagerDashboardTests
    {
        private static DashboardDay Day(DateTime date) => new(date, 1000m, 500m, 100m, 50m, 900m, 200m, 10, 300m, 200m);
        [Fact] public void NetRevenueExcludesRefunds() => Assert.Equal(1350m, Day(DateTime.Today).Net);
        [Fact] public void GrossProfitUsesActualCost() => Assert.Equal(450m, Day(DateTime.Today).GrossProfit);
        [Fact] public void OperatingResultDeductsExpenses() => Assert.Equal(250m, Day(DateTime.Today).OperatingResult);
        [Fact] public void RestrictedStockIsNotUsable() { var p = new DashboardProduct(1, "Sugar", "Grocery", "kg", 10, 5, 4, 100, 12, DateTime.Today); Assert.Equal(11m, p.Usable); Assert.True(p.Low); Assert.Equal(1500m, p.StockValue); }
        [Fact] public void RestrictedRackHasPriority() { var r = new DashboardRack("R1", 1, 100, 70, 20, 10); Assert.Equal("Restricted", r.Status); Assert.Equal(50m, r.Usable); Assert.Equal(70d, r.Fill); }
        [Fact] public void EmptyRackIsNotReady() => Assert.Equal("Empty", new DashboardRack("R1", 1, 100, 0, 0, 10).Status);
        [Fact] public void RefillThresholdIsInclusive() => Assert.Equal("Refill", new DashboardRack("R1", 1, 100, 10, 0, 10).Status);
        [Fact] public void StockValueUsesActualBatchSum() { var p = new DashboardProduct(1, "Sugar", "Grocery", "kg", 10, 5, 4, 100, 12, null) { ExactStockValue = 1234.56m }; Assert.Equal(1234.56m, p.StockValue); }
        [Fact] public void InactiveProductIsNotReorderAlert() { var p = new DashboardProduct(1, "Sugar", "Grocery", "kg", 0, 0, 0, 100, 12, null) { Active = false }; Assert.False(p.Low); }
        [Fact] public void InactivityStartsFromLaterReceiptOrSale() { var date = new DateTime(2026, 12, 17); var p = new DashboardProduct(1, "Sugar", "Grocery", "kg", 10, 5, 0, 100, 12, date.AddDays(-30)) { LastReceipt = date.AddDays(-2) }; Assert.Equal(date.AddDays(-2), p.InactivitySince!.Value); }
        [Fact] public void InactiveEmptyRackNotReady() => Assert.Equal("Inactive", new DashboardRack("R1", 1, 100, 0, 0, 10) { Active = false }.Status);
        [Fact] public void PeriodAnchorsToSnapshot() { var d = new DateTime(2026, 12, 17); var s = new ManagerDashboardSnapshot { Summary = new DashboardSummary(d, 0, 0, 0, 0, 0, 0, 0) }; s.Days.Add(Day(d.AddDays(-7))); s.Days.Add(Day(d.AddDays(-6))); s.Days.Add(Day(d)); s.Days.Add(Day(d.AddDays(1))); Assert.Equal(2, s.Period(7).Count); }
    }
}
