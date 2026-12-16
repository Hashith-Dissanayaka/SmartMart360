using System;
using Xunit;
using SmartMart360.Core.Services.Business.Inventory;

namespace SmartMart360.Tests.Business.Inventory
{
    public class SmartRackRulesTests
    {
        [Theory]
        [InlineData("Manager", true, true)]
        [InlineData("Stock Keeper", true, false)]
        [InlineData("Cashier", false, false)]
        [InlineData("Admin", false, false)]
        [InlineData("Unknown", false, false)]
        public void Access(string role, bool read, bool configure)
        {
            Assert.Equal(read, SmartRackRules.CanAccess(role));
            Assert.Equal(configure, SmartRackRules.CanConfigure(role));
        }
        [Fact] public void EmptyRackCanChangeProduct() => SmartRackRules.ValidateProductChange(1, 2, 0);
        [Fact] public void NonEmptyRackCannotChangeProduct() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateProductChange(1, 2, 1));
        [Fact] public void SameProductWithStockCanEdit() => SmartRackRules.ValidateProductChange(1, 1, 5);
        [Fact] public void MaximumFillLimitedBySpace() => Assert.Equal(3m, SmartRackRules.MaxFill(3, 9, false));
        [Fact] public void MaximumFillLimitedByWarehouse() => Assert.Equal(2m, SmartRackRules.MaxFill(8, 2, false));
        [Fact] public void MaximumFillRoundsDownForPieces() => Assert.Equal(2m, SmartRackRules.MaxFill(3, 2.9m, false));
        [Fact] public void MaximumFillRoundsDownForWeight() => Assert.Equal(1.234m, SmartRackRules.MaxFill(3, 1.2349m, true));
        [Fact] public void MaximumFillNoStock() => Assert.Equal(0m, SmartRackRules.MaxFill(3, 0, false));
        [Fact] public void SuggestedRefillWholeUnits() => Assert.Equal(2m, SmartRackRules.SuggestedRefill(11, false));
        [Fact] public void SuggestedRefillSmallCapacity() => Assert.Equal(0m, SmartRackRules.SuggestedRefill(1, false));
        [Fact] public void SuggestedRefillDecimal() => Assert.Equal(0.375m, SmartRackRules.SuggestedRefill(1.5m, true));
        [Fact] public void ZeroQuantityRejected() => Assert.False(SmartRackRules.ValidQuantity(0, true));
        [Fact] public void NegativeQuantityRejected() => Assert.False(SmartRackRules.ValidQuantity(-1, true));
        [Fact] public void FractionalPiecesRejected() => Assert.False(SmartRackRules.ValidQuantity(1.5m, false));
        [Fact] public void FractionalWeightAllowed() => Assert.True(SmartRackRules.ValidQuantity(1.125m, true));
        [Fact] public void FourDecimalPlacesRejected() => Assert.False(SmartRackRules.ValidQuantity(1.0001m, true));
        [Fact] public void CapacityBelowCurrentRejected() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateCapacity(10, 2, false, 11));
        [Fact] public void RefillAtCapacityRejected() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateCapacity(10, 10, false, 0));
        [Fact] public void NegativeRefillRejected() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateCapacity(10, -1, false, 0));
        [Fact] public void ZeroRefillAllowed() => SmartRackRules.ValidateCapacity(10, 0, false, 0);
        [Fact] public void ValidCapacityAllowed() => SmartRackRules.ValidateCapacity(10, 3, false, 5);
        [Fact] public void InsufficientSourceRejected() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateTransfer(6, false, 5, 10, true));
        [Fact] public void CapacityExceededRejected() => Assert.Throws<ArgumentException>(() => SmartRackRules.ValidateTransfer(6, false, 10, 5, true));
        [Fact] public void ExactSpaceAllowed() => SmartRackRules.ValidateTransfer(5, false, 10, 5, true);
        [Fact] public void ReturnNotLimitedByRackFreeSpace() => SmartRackRules.ValidateTransfer(5, false, 10, 0, false);
        [Fact] public void InactiveStatus() => Assert.Equal("Inactive", SmartRackRules.Status(false, true, 0, 0, 1));
        [Fact] public void InactiveProductStatus() => Assert.Equal("Product inactive", SmartRackRules.Status(true, false, 0, 0, 1));
        [Fact] public void RestrictedStatus() => Assert.Equal("Restricted stock", SmartRackRules.Status(true, true, 10, 5, 1));
        [Fact] public void EmptyStatus() => Assert.Equal("Empty", SmartRackRules.Status(true, true, 0, 0, 1));
        [Fact] public void RefillAtThreshold() => Assert.Equal("Refill required", SmartRackRules.Status(true, true, 5, 5, 5));
        [Fact] public void ReadyAboveThreshold() => Assert.Equal("Ready", SmartRackRules.Status(true, true, 6, 6, 5));
    }
}
