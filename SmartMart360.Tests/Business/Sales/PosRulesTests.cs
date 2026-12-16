using System;
using System.Linq;
using Xunit;
using SmartMart360.Core.Services.Business.Sales;
namespace SmartMart360.Tests.Business.Sales
{
    public class PosRulesTests
    {
        [Fact] public void ExactCountAutoCloses() => Assert.True(PosRules.CanAutoCloseShift(32400m, 32400m));
        [Fact] public void ZeroCountAutoCloses() => Assert.True(PosRules.CanAutoCloseShift(0m, 0m));
        [Fact] public void OneCentShortageRequiresReview() => Assert.False(PosRules.CanAutoCloseShift(32400m, 32399.99m));
        [Fact] public void OneCentOverageRequiresReview() => Assert.False(PosRules.CanAutoCloseShift(32400m, 32400.01m));
        [Fact] public void NegativeLedgerRejected() => Assert.Throws<ArgumentException>(() => PosRules.CanAutoCloseShift(-1m, 0m));
        [Fact] public void InvalidPrecisionRejected() => Assert.Throws<ArgumentException>(() => PosRules.CanAutoCloseShift(1.001m, 1m));
        [Fact] public void ShiftCountZero() => Assert.Equal(0m, PosRules.CashCountTotal(new int[18]));
        [Fact] public void ShiftCountNotesCoinsAndCents() { var a = new int[18]; a[0] = 6; a[3] = 4; a[5] = 4; a[8] = 1; a[12] = 1; Assert.Equal(32410.50m, PosRules.CashCountTotal(a)); }
        [Fact] public void ShiftCountNegativeRejected() { var a = new int[18]; a[0] = -1; Assert.Throws<ArgumentException>(() => PosRules.CashCountTotal(a)); }
        [Fact] public void ShiftCountShapeRejected() => Assert.Throws<ArgumentException>(() => PosRules.CashCountTotal(new int[1]));
        [Fact] public void ShiftCountExcessRejected() { var a = new int[18]; a[0] = 1000001; Assert.Throws<ArgumentException>(() => PosRules.CashCountTotal(a)); }
        [Theory][InlineData("Manager", 2, 1, true)][InlineData("Manager", 1, 1, false)][InlineData("Cashier", 2, 1, false)] public void ShiftApprovalPermission(string role, int reviewer, int submitter, bool expected) => Assert.Equal(expected, PosRules.CanApproveShift(role, reviewer, submitter));
        [Theory]
        [InlineData("Cashier", true, false)]
        [InlineData("Manager", true, true)]
        [InlineData("Stock Keeper", false, false)]
        [InlineData("Admin", false, false)]
        public void Permissions(string role, bool access, bool discount) { Assert.Equal(access, PosRules.CanAccess(role)); Assert.Equal(discount, PosRules.CanDiscount(role)); }
        [Fact] public void PositiveWholeQuantity() => Assert.True(PosRules.ValidQuantity(2, false));
        [Fact] public void FractionalPiecesRejected() => Assert.False(PosRules.ValidQuantity(1.5m, false));
        [Fact] public void FractionalWeightAllowed() => Assert.True(PosRules.ValidQuantity(1.125m, true));
        [Fact] public void ExcessPrecisionRejected() => Assert.False(PosRules.ValidQuantity(1.0001m, true));
        [Fact] public void ZeroRejected() => Assert.False(PosRules.ValidQuantity(0, true));
        [Fact] public void NegativeRejected() => Assert.False(PosRules.ValidQuantity(-1, true));
        [Fact] public void LineRoundsAwayFromZero() => Assert.Equal(1.01m, PosRules.LineTotal(1.005m, 1, true));
        [Fact] public void ZeroPriceRejected() => Assert.Throws<ArgumentException>(() => PosRules.LineTotal(1, 0, false));
        [Fact] public void SubtotalMinusDiscount() => Assert.Equal(90m, PosRules.Net(100, 10, "Manager"));
        [Fact] public void CashierDiscountBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Net(100, 1, "Cashier"));
        [Fact] public void CashierNoDiscount() => Assert.Equal(100m, PosRules.Net(100, 0, "Cashier"));
        [Fact] public void FullDiscountBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Net(100, 100, "Manager"));
        [Fact] public void NegativeDiscountBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Net(100, -1, "Manager"));
        [Fact] public void ChangeCorrect() => Assert.Equal(20m, PosRules.Change(80, "Cash", 100, ""));
        [Fact] public void CashShortBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Change(80, "Cash", 79, ""));
        [Fact] public void ExactCardApproved() => Assert.Equal(0m, PosRules.Change(80, "Card", 80, "TERM-123"));
        [Fact] public void CardReferenceRequired() => Assert.Throws<ArgumentException>(() => PosRules.Change(80, "Card", 80, ""));
        [Fact] public void CardOverpaymentBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Change(80, "Card", 81, "TERM-123"));
        [Fact] public void UnknownMethodBlocked() => Assert.Throws<ArgumentException>(() => PosRules.Change(80, "Other", 80, ""));
        [Fact] public void MoneyPrecisionChecked() => Assert.False(PosRules.ValidMoney(1.001m));
        [Fact] public void PercentageDiscountRounds() => Assert.Equal(2.51m, PosRules.PercentageDiscount(50.10m, 5m));
        [Fact] public void PercentageCannotBeHundred() => Assert.Throws<ArgumentException>(() => PosRules.PercentageDiscount(100m, 100m));
        [Fact] public void PercentageCannotBeNegative() => Assert.Throws<ArgumentException>(() => PosRules.PercentageDiscount(100m, -1m));
        [Fact] public void PercentagePrecisionChecked() => Assert.Throws<ArgumentException>(() => PosRules.PercentageDiscount(100m, 1.001m));
        [Fact] public void ReturnPortionConservesCents() => Assert.Equal(10m, PosRules.RefundPortion(10m, 3m, 0m, 1m) + PosRules.RefundPortion(10m, 3m, 1m, 1m) + PosRules.RefundPortion(10m, 3m, 2m, 1m));
        [Fact] public void ReturnCannotExceedSold() => Assert.Throws<ArgumentException>(() => PosRules.RefundPortion(100m, 2m, 1m, 2m));
        [Fact] public void DiscountedPartialRefund() => Assert.Equal(45m, PosRules.RefundNet(100m, 90m, 0m, 50m, 0m));
        [Fact] public void FinalRefundConservesNet() => Assert.Equal(45m, PosRules.RefundNet(100m, 90m, 50m, 50m, 45m));
        [Fact] public void RefundCannotExceedReceipt() => Assert.Throws<ArgumentException>(() => PosRules.RefundNet(100m, 90m, 90m, 11m, 81m));
        [Fact] public void RefundRoundingUsesCumulativeTotal() => Assert.Equal(0.01m, PosRules.RefundNet(3m, 0.02m, 1m, 2m, 0.01m));
        [Fact] public void ChangePiecesConserveRupees() => Assert.Equal(2570m, PosRules.ChangePieces(2570m).Sum(p => p.Denomination * p.Count));
        [Fact] public void ChangePiecesConserveCents() => Assert.Equal(12.83m, PosRules.ChangePieces(12.83m).Sum(p => p.Denomination * p.Count));
        [Fact] public void ChangeDoesNotSuggestTwoHundredNotes() { var pieces = PosRules.ChangePieces(400m); Assert.Single(pieces); Assert.Equal((100m, 4m), pieces[0]); }
        [Fact] public void ChangeUsesRupeeCoins() { var pieces = PosRules.ChangePieces(18m); Assert.Equal(new[] { 10m, 5m, 2m, 1m }, pieces.Select(p => p.Denomination).ToArray()); }
        [Fact] public void ChangePiecesZeroIsEmpty() => Assert.Empty(PosRules.ChangePieces(0));
        [Fact] public void ChangePiecesNegativeBlocked() => Assert.Throws<ArgumentException>(() => PosRules.ChangePieces(-1));
        [Fact] public void ChangePiecesExtraPrecisionBlocked() => Assert.Throws<ArgumentException>(() => PosRules.ChangePieces(0.001m));
        [Fact] public void ChangePiecesUsesLargeNotes() { var p = PosRules.ChangePieces(2570m); Assert.Equal((2000m, 1m), p[0]); Assert.Equal((500m, 1m), p[1]); Assert.Equal((50m, 1m), p[2]); Assert.Equal((20m, 1m), p[3]); Assert.Equal(4, p.Count); }
        [Fact]
        public void ChangeOptionsFourHundredHaveThreeDistinctExactWays()
        { var o = PosRules.ChangeOptions(400m); Assert.Equal(3, o.Count); Assert.Equal(3, o.Select(p => string.Join(";", p.Select(x => x.ToString()))).Distinct().Count()); foreach (var p in o) { Assert.Equal(400m, p.Sum(x => x.Denomination * x.Count)); Assert.DoesNotContain(p, x => x.Denomination == 200m); } }
        [Fact] public void ChangeOptionsSmallAmountNotFabricated() { var o = PosRules.ChangeOptions(1m); Assert.Single(o); Assert.Single(o[0]); }
        [Fact] public void ChangeOptionsZeroEmpty() => Assert.Empty(PosRules.ChangeOptions(0));
        [Fact] public void ChangeOptionsFractionalConserveCents() { foreach (var p in PosRules.ChangeOptions(12.83m)) Assert.Equal(12.83m, p.Sum(x => x.Denomination * x.Count)); }
        [Fact] public void ChangeOptionsDoNotInventCentCoinsForWholeAmount() { foreach (var p in PosRules.ChangeOptions(18m)) Assert.All(p, x => Assert.True(x.Denomination >= 1)); }
        [Fact] public void ChangeOptionsRejectNegative() => Assert.Throws<ArgumentException>(() => PosRules.ChangeOptions(-1));
    }
}
