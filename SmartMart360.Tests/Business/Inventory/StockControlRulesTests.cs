using System;
using SmartMart360.Core.Services.Business.Inventory;
using Xunit;

namespace SmartMart360.Tests.Business.Inventory
{
    public class StockControlRulesTests
    {
        private static decimal Apply(string action, decimal amount, bool recalled = false, bool expired = false, bool active = true, bool fraction = true, string reason = "Verified physical count", decimal allowance = 5)
            => StockControlRules.GetNewQuantity(action, amount, 10m, 20m, allowance, recalled, expired, active, fraction, reason);
        [Theory]
        [InlineData("Manager", true)]
        [InlineData("Stock Keeper", false)]
        [InlineData("Cashier", false)]
        [InlineData("Admin", false)]
        public void ManagerOnly(string role, bool expected) => Assert.Equal(expected, StockControlRules.CanWrite(role));
        [Fact] public void RecallKeepsQuantity() => Assert.Equal(10m, Apply("Recall", 0));
        [Fact] public void ReleaseKeepsQuantity() => Assert.Equal(10m, Apply("Release recall", 0, true));
        [Fact] public void DuplicateRecallBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Recall", 0, true));
        [Fact] public void InvalidReleaseBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Release recall", 0));
        [Fact] public void RecallCannotMoveQuantity() => Assert.Throws<InvalidOperationException>(() => Apply("Recall", 1));
        [Fact] public void DamageDecreases() => Assert.Equal(7m, Apply("Damaged disposal", 3));
        [Fact] public void FullDisposalAllowed() => Assert.Equal(0m, Apply("Damaged disposal", 10));
        [Fact] public void ExcessBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Damaged disposal", 11));
        [Fact] public void NegativeBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count decrease", -1));
        [Fact] public void ZeroBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count decrease", 0));
        [Fact] public void FractionBlockedForPieces() => Assert.Throws<InvalidOperationException>(() => Apply("Count decrease", 1.5m, fraction: false));
        [Fact] public void DecimalPrecisionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count decrease", 0.0001m));
        [Fact] public void FractionAllowed() => Assert.Equal(8.5m, Apply("Count decrease", 1.5m));
        [Fact] public void ExpiredDisposalAllowed() => Assert.Equal(8m, Apply("Expired disposal", 2, expired: true));
        [Fact] public void InDateExpiryDisposalBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Expired disposal", 2));
        [Fact] public void RecallDisposalAllowed() => Assert.Equal(8m, Apply("Recall disposal", 2, true));
        [Fact] public void UnrecalledDisposalBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Recall disposal", 2));
        [Fact] public void MissingReasonBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count decrease", 2, reason: " "));
        [Fact] public void CountCorrectionAllowed() => Assert.Equal(15m, Apply("Count increase", 5));
        [Fact] public void ExcessCorrectionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count increase", 6));
        [Fact] public void ExpiredCorrectionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count increase", 2, expired: true));
        [Fact] public void RecalledCorrectionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count increase", 2, recalled: true));
        [Fact] public void InactiveCorrectionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Count increase", 2, active: false));
        [Fact] public void UnknownActionBlocked() => Assert.Throws<InvalidOperationException>(() => Apply("Unknown", 2));
    }
}
