using System;
using System.Collections.Generic;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class GoodsReceivingRulesTests
    {
        private static readonly DateTime Today = new(2026, 12, 14);
        private static ReceiptOrderLine Line(decimal prior = 0, bool expiry = false, bool decimals = false) => new()
        {
            PreviouslyAccepted = prior,
            TracksExpiry = expiry,
            OrderItem = new PurchaseOrderItem { PurchaseOrderItemId = 1, ProductId = 10, ProductNameSnapshot = "Milk", BaseUnitSnapshot = "Each", PurchaseUnitSnapshot = "Box", ConversionFactor = 12, OrderedQuantity = 10, OrderedBaseQuantity = 120, OrderPurchaseCost = 1200, BaseAllowsDecimal = decimals }
        };
        private static GoodsReceivedItem Item(decimal received = 12, decimal rejected = 0, decimal cost = 1200) => new() { PurchaseOrderItemId = 1, ReceivedQuantity = received, RejectedQuantity = rejected, ActualPurchaseCost = cost, RejectionReason = rejected > 0 ? "Damaged" : null, PriceChangeReason = cost != 1200 ? "Invoice price changed" : null };
        private static GoodsReceivedNote Note(params GoodsReceivedItem[] items) { var n = new GoodsReceivedNote { ReceivedDate = Today, DeliveryReference = "DN-001", CreatedBy = 4 }; n.Items.AddRange(items); return n; }
        [Theory]
        [InlineData("Manager", true)]
        [InlineData("Stock Keeper", true)]
        [InlineData("Cashier", false)]
        [InlineData("Admin", false)]
        [InlineData("Unknown", false)]
        public void AccessRoles(string role, bool expected) => Assert.Equal(expected, GoodsReceivingRules.CanAccess(role));
        [Theory]
        [InlineData("Manager", 8, "Draft", true)]
        [InlineData("Stock Keeper", 4, "Draft", true)]
        [InlineData("Stock Keeper", 5, "Draft", false)]
        [InlineData("Manager", 4, "Completed", false)]
        [InlineData("Manager", 4, "Cancelled", false)]
        [InlineData("Cashier", 4, "Draft", false)]
        public void DraftEditPermissions(string role, int user, string status, bool expected) { var n = Note(); n.Status = status; Assert.Equal(expected, GoodsReceivingRules.CanEdit(role, user, n)); }
        [Theory]
        [InlineData(PurchaseOrderStatus.Ordered, true)]
        [InlineData(PurchaseOrderStatus.PartiallyReceived, true)]
        [InlineData(PurchaseOrderStatus.Received, false)]
        [InlineData(PurchaseOrderStatus.Draft, false)]
        [InlineData(PurchaseOrderStatus.PendingApproval, false)]
        [InlineData(PurchaseOrderStatus.Cancelled, false)]
        [InlineData(PurchaseOrderStatus.Closed, false)]
        [InlineData(PurchaseOrderStatus.Returned, false)]
        [InlineData(PurchaseOrderStatus.Rejected, false)]
        public void OnlyOpenOrdersReceive(PurchaseOrderStatus status, bool expected) => Assert.Equal(expected, GoodsReceivingRules.CanReceive(status));
        [Fact] public void AcceptedStockAndCostExcludeRejectedGoods() { var row = Item(12, 2); Assert.Equal(1000m, GoodsReceivingRules.ValidateItems(Note(row), new[] { Line() }, Today, true)); Assert.Equal(10m, row.AcceptedQuantity); Assert.Equal(100m, row.ActualUnitCost); }
        [Fact] public void AllRejectedAddsNoValueOrStock() { var row = Item(12, 12); Assert.Equal(0m, GoodsReceivingRules.ValidateItems(Note(row), new[] { Line(expiry: true) }, Today, true)); Assert.Equal(PurchaseOrderStatus.Ordered, GoodsReceivingRules.StatusAfterReceipt(new[] { Line() }, new[] { row })); }
        [Fact] public void MultipleBatchesAreAggregated() { var rows = new[] { Item(30), Item(20) }; Assert.Equal(5000m, GoodsReceivingRules.ValidateItems(Note(rows), new[] { Line(70) }, Today, true)); Assert.Equal(PurchaseOrderStatus.Received, GoodsReceivingRules.StatusAfterReceipt(new[] { Line(70) }, rows)); }
        [Fact] public void MultipleBatchesCannotExceedRemaining() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(30), Item(21)), new[] { Line(70) }, Today, true));
        [Fact] public void ExcessMayBeRejectedWithoutStock() { var row = Item(20, 15); Assert.Equal(500m, GoodsReceivingRules.ValidateItems(Note(row), new[] { Line(115) }, Today, true)); }
        [Fact] public void PartialStatus() { var rows = new[] { Item(12) }; Assert.Equal(PurchaseOrderStatus.PartiallyReceived, GoodsReceivingRules.StatusAfterReceipt(new[] { Line() }, rows)); }
        [Fact] public void MissingExpiryRejected() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item()), new[] { Line(expiry: true) }, Today, true));
        [Fact] public void FutureExpiryAccepted() { var r = Item(); r.ExpiryDate = Today.AddDays(1); Assert.Equal(1200m, GoodsReceivingRules.ValidateItems(Note(r), new[] { Line(expiry: true) }, Today, true)); }
        [Fact] public void ExpiredOnConfirmationRejected() { var n = Note(Item()); n.ReceivedDate = Today.AddDays(-3); n.Items[0].ExpiryDate = Today.AddDays(-1); Assert.Equal(1200m, GoodsReceivingRules.ValidateItems(n, new[] { Line(expiry: true) }, Today, false)); Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(n, new[] { Line(expiry: true) }, Today, true)); }
        [Fact] public void WholeBaseUnitRequired() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(1.5m)), new[] { Line() }, Today, true));
        [Fact] public void FractionalBaseUnitAllowed() => Assert.Equal(150m, GoodsReceivingRules.ValidateItems(Note(Item(1.5m)), new[] { Line(decimals: true) }, Today, true));
        [Theory]
        [InlineData(0, 0)]
        [InlineData(-1, 0)]
        [InlineData(12, -1)]
        [InlineData(12, 13)]
        public void InvalidQuantities(int received, int rejected) => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(received, rejected)), new[] { Line() }, Today, true));
        [Fact] public void MissingRejectionReasonBlocked() { var r = Item(12, 1); r.RejectionReason = null; Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(r), new[] { Line() }, Today, true)); }
        [Fact] public void WrongOrderItemBlocked() { var r = Item(); r.PurchaseOrderItemId = 99; Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(r), new[] { Line() }, Today, true)); }
        [Fact] public void PriceVarianceNeedsReason() { var r = Item(cost: 1500); r.PriceChangeReason = null; Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(r), new[] { Line() }, Today, true)); }
        [Fact] public void ManagerMustExplicitlyAcceptVariance() { var n = Note(Item(cost: 1500)); GoodsReceivingRules.ValidateItems(n, new[] { Line() }, Today, false); Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.RequireConfirmationRole("Stock Keeper", n, true)); Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.RequireConfirmationRole("Manager", n, false)); GoodsReceivingRules.RequireConfirmationRole("Manager", n, true); }
        [Fact] public void NormalStockKeeperConfirmationAllowed() { var n = Note(Item()); GoodsReceivingRules.ValidateItems(n, new[] { Line() }, Today, true); GoodsReceivingRules.RequireConfirmationRole("Stock Keeper", n, false); }
        [Fact] public void ZeroCostBlocked() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(cost: 0)), new[] { Line() }, Today, true));
        [Fact] public void MissingReferenceBlocked() { var n = Note(Item()); n.DeliveryReference = " "; Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateHeader(n, Today, Today)); }
        [Fact] public void FutureReceiptBlocked() { var n = Note(Item()); n.ReceivedDate = Today.AddDays(1); Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateHeader(n, Today, Today)); }
        [Fact] public void BeforeOrderReceiptBlocked() { var n = Note(Item()); n.ReceivedDate = Today.AddDays(-1); Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateHeader(n, Today, Today)); }
        [Fact] public void EmptyReceiptBlocked() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateHeader(Note(), Today, Today));
        [Fact] public void AllRejectedAfterPartialPreservesStatus() => Assert.Equal(PurchaseOrderStatus.PartiallyReceived, GoodsReceivingRules.StatusAfterReceipt(new[] { Line(20) }, new[] { Item(10, 10) }));
        [Fact] public void FullReceiptOfOneProductDoesNotCompleteMultipleProducts() { var second = Line(); second.OrderItem.PurchaseOrderItemId = 2; Assert.Equal(PurchaseOrderStatus.PartiallyReceived, GoodsReceivingRules.StatusAfterReceipt(new[] { Line(), second }, new[] { Item(120) })); }
        [Fact] public void MoreThanThreeDecimalsBlocked() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(1.0001m)), new[] { Line(decimals: true) }, Today, true));
        [Fact] public void MoreThanTwoCostDecimalsBlocked() => Assert.Throws<InvalidOperationException>(() => GoodsReceivingRules.ValidateItems(Note(Item(cost: 100.001m)), new[] { Line() }, Today, true));
        [Fact] public void ValidHeaderAccepted() => GoodsReceivingRules.ValidateHeader(Note(Item()), Today, Today);
    }
}
