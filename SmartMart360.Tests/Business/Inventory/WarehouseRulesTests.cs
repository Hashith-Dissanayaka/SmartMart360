using System;
using Xunit;
using SmartMart360.Core.Services.Business.Inventory;

namespace SmartMart360.Tests.Business.Inventory
{
    public class WarehouseRulesTests
    {
        private static readonly DateTime Today = new(2026, 12, 16);
        [Theory]
        [InlineData("Manager", true)]
        [InlineData("Stock Keeper", true)]
        [InlineData("Admin", false)]
        [InlineData("Cashier", false)]
        [InlineData("Unknown", false)]
        [InlineData("", false)]
        public void AccessMatchesExistingPermissions(string role, bool allowed) => Assert.Equal(allowed, WarehouseRules.CanAccess(role));

        [Theory]
        [InlineData(-1, "Expired", true)]
        [InlineData(0, "Expires today", true)]
        [InlineData(1, "Expiring soon", false)]
        [InlineData(30, "Expiring soon", false)]
        [InlineData(31, "In date", false)]
        public void ExpiryBoundaries(int days, string status, bool restricted)
        {
            Assert.Equal(status, WarehouseRules.ExpiryStatus(true, Today.AddDays(days), Today));
            Assert.Equal(restricted, WarehouseRules.IsRestricted(true, Today.AddDays(days), Today));
        }
        [Fact] public void MissingRequiredExpiryIsRestricted() => Assert.True(WarehouseRules.IsRestricted(true, null, Today));
        [Fact] public void NonTrackedItemWithoutExpiryIsAllowed() => Assert.Equal("No expiry", WarehouseRules.ExpiryStatus(false, null, Today));
        [Fact] public void ProvidedExpiryStillAppliesToNonTrackedItem() => Assert.True(WarehouseRules.IsRestricted(false, Today, Today));
        [Fact] public void ExpiryUsesCalendarDate() => Assert.Equal("Expires today", WarehouseRules.ExpiryStatus(true, Today.AddHours(23), Today.AddHours(1)));

        [Theory]
        [InlineData(false, 100, 100, 10, "Inactive")]
        [InlineData(true, 0, 0, 10, "Out of stock")]
        [InlineData(true, 100, 0, 10, "Restricted")]
        [InlineData(true, 100, 5, 10, "Low stock")]
        [InlineData(true, 10, 10, 10, "Low stock")]
        [InlineData(true, 11, 11, 10, "In stock")]
        [InlineData(true, 100, 50, 10, "In stock")]
        public void StatusUsesInDateWarehouseQuantity(bool active, int physical, int inDate, int minimum, string expected)
            => Assert.Equal(expected, WarehouseRules.StockStatus(active, physical, inDate, minimum));
        [Fact] public void FractionalStockUsesExactDecimal() => Assert.Equal("Low stock", WarehouseRules.StockStatus(true, 0.125m, 0.125m, 0.250m));
    }
}
