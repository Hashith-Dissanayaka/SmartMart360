using System;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class PurchaseOrderValidationServiceTests
    {
        private PurchaseOrderItem CreateItem()
        {
            return new PurchaseOrderItem
            {
                ProductId = 1,
                PurchaseUnitId = 1,
                ProductNameSnapshot = "White Sugar",
                BarcodeSnapshot = "QA-SUGAR",
                PurchaseUnitSnapshot = "Sack",
                BaseUnitSnapshot = "Kilogram",
                ConversionFactor = 50m,
                OrderedQuantity = 2m,
                BaseAllowsDecimal = true,
                ReferencePurchaseCost = 10000m,
                OrderPurchaseCost = 12000m
            };
        }

        private PurchaseOrder CreateOrder()
        {
            PurchaseOrder order = new PurchaseOrder { SupplierId = 1, SupplierNameSnapshot = "QA Supplier", CreatedBy = 1, OrderDate = new DateTime(2026, 12, 13), CreditDays = 30 };
            order.Items.Add(CreateItem());
            return order;
        }

        [Fact]
        public void ValidDraftAccepted()
        {
            Assert.Equal("", PurchaseOrderValidationService.ValidateDraft(CreateOrder()));
        }
        [Fact]
        public void NullOrderRejected()
        {
            Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(null));
        }
        [Fact]
        public void NullItemRejected()
        {
            Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(null));
        }
        [Fact]
        public void MissingSupplierRejected() { PurchaseOrder order = CreateOrder(); order.SupplierId = 0; Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void MissingCreatorRejected() { PurchaseOrder order = CreateOrder(); order.CreatedBy = 0; Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void MissingSupplierSnapshotRejected() { PurchaseOrder order = CreateOrder(); order.SupplierNameSnapshot = " "; Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void SavedOrderRequiresNumber() { PurchaseOrder order = CreateOrder(); order.PurchaseOrderId = 1; Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Theory]
        [InlineData(-1, false)]
        [InlineData(0, true)]
        [InlineData(365, true)]
        [InlineData(366, false)]
        public void CreditDaysValidated(int days, bool valid) { PurchaseOrder order = CreateOrder(); order.CreditDays = days; Assert.Equal(valid, PurchaseOrderValidationService.ValidateDraft(order) == ""); }
        [Fact]
        public void PastDeliveryRejected() { PurchaseOrder order = CreateOrder(); order.ExpectedDeliveryDate = order.OrderDate.AddDays(-1); Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void SameDayDeliveryAccepted() { PurchaseOrder order = CreateOrder(); order.ExpectedDeliveryDate = order.OrderDate; Assert.Equal("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void LongNotesRejected() { PurchaseOrder order = CreateOrder(); order.Notes = new string('a', 501); Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void EmptyDraftAllowedButConfirmationBlocked()
        {
            PurchaseOrder order = CreateOrder(); order.Items.Clear();
            Assert.Equal("", PurchaseOrderValidationService.ValidateDraft(order));
            Assert.NotEqual("", PurchaseOrderValidationService.ValidateForConfirmation(order));
        }
        [Fact]
        public void ValidOrderCanBeConfirmed()
        {
            Assert.Equal("", PurchaseOrderValidationService.ValidateForConfirmation(CreateOrder()));
        }
        [Fact]
        public void ConfirmedOrderCannotBeEdited() { PurchaseOrder order = CreateOrder(); order.Status = PurchaseOrderStatus.Ordered; Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void MissingProductRejected() { PurchaseOrderItem item = CreateItem(); item.ProductId = 0; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void MissingConfigurationRejected() { PurchaseOrderItem item = CreateItem(); item.PurchaseUnitId = 0; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void MissingBarcodeRejected() { PurchaseOrderItem item = CreateItem(); item.BarcodeSnapshot = ""; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void LongSnapshotRejected() { PurchaseOrderItem item = CreateItem(); item.PurchaseUnitSnapshot = new string('x', 51); Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void DuplicateConfigurationRejected() { PurchaseOrder order = CreateOrder(); order.Items.Add(CreateItem()); Assert.NotEqual("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void DifferentConfigurationsOfSameProductAllowed() { PurchaseOrder order = CreateOrder(); PurchaseOrderItem item = CreateItem(); item.PurchaseUnitId = 2; item.ConversionFactor = 25m; order.Items.Add(item); Assert.Equal("", PurchaseOrderValidationService.ValidateDraft(order)); }
        [Fact]
        public void FractionalSackRejected() { PurchaseOrderItem item = CreateItem(); item.OrderedQuantity = 1.5m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void FractionalPurchaseAllowedWhenUnitAllowsIt() { PurchaseOrderItem item = CreateItem(); item.PurchaseAllowsDecimal = true; item.OrderedQuantity = 1.5m; Assert.Equal("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void FractionalWholeBaseUnitRejected() { PurchaseOrderItem item = CreateItem(); item.BaseAllowsDecimal = false; item.ConversionFactor = 1.25m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void NegativeReferenceCostRejected() { PurchaseOrderItem item = CreateItem(); item.ReferencePurchaseCost = -1m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void ZeroReferenceCostAllowed() { PurchaseOrderItem item = CreateItem(); item.ReferencePurchaseCost = 0m; Assert.Equal("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void ZeroOrderCostRejected() { PurchaseOrderItem item = CreateItem(); item.OrderPurchaseCost = 0m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void ExcessQuantityPrecisionRejected() { PurchaseOrderItem item = CreateItem(); item.PurchaseAllowsDecimal = true; item.OrderedQuantity = 0.0001m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Fact]
        public void OverflowReturnsValidationError() { PurchaseOrderItem item = CreateItem(); item.OrderedQuantity = 999999999999999m; item.ConversionFactor = 999999999999999m; Assert.NotEqual("", PurchaseOrderValidationService.ValidateItem(item)); }
        [Theory]
        [InlineData(PurchaseOrderStatus.Draft, PurchaseOrderStatus.Ordered, false, null, true)]
        [InlineData(PurchaseOrderStatus.Draft, PurchaseOrderStatus.Cancelled, false, "No longer needed", true)]
        [InlineData(PurchaseOrderStatus.Ordered, PurchaseOrderStatus.Cancelled, false, "Supplier unavailable", true)]
        [InlineData(PurchaseOrderStatus.Ordered, PurchaseOrderStatus.Cancelled, true, "Cancel", false)]
        [InlineData(PurchaseOrderStatus.PartiallyReceived, PurchaseOrderStatus.Closed, true, "Remaining quantity waived", true)]
        [InlineData(PurchaseOrderStatus.PartiallyReceived, PurchaseOrderStatus.Closed, false, "Close", false)]
        [InlineData(PurchaseOrderStatus.Ordered, PurchaseOrderStatus.Received, false, null, false)]
        [InlineData(PurchaseOrderStatus.Ordered, PurchaseOrderStatus.PartiallyReceived, false, null, false)]
        [InlineData(PurchaseOrderStatus.Received, PurchaseOrderStatus.Draft, true, null, false)]
        [InlineData(PurchaseOrderStatus.Cancelled, PurchaseOrderStatus.Ordered, false, null, false)]
        [InlineData(PurchaseOrderStatus.Ordered, PurchaseOrderStatus.Cancelled, false, " ", false)]
        public void ManualTransitionsValidated(PurchaseOrderStatus current, PurchaseOrderStatus target, bool accepted, string? reason, bool valid)
        { Assert.Equal(valid, PurchaseOrderValidationService.ValidateManualTransition(current, target, accepted, reason) == ""); }
        [Fact]
        public void LongReasonRejected()
        {
            Assert.NotEqual("", PurchaseOrderValidationService.ValidateReason(new string('a', 501)));
        }
        [Fact]
        public void NormalizeNotesAndDeliveryDate()
        {
            PurchaseOrder order = CreateOrder(); order.Notes = "  urgent  "; order.ExpectedDeliveryDate = order.OrderDate.AddHours(9);
            PurchaseOrderValidationService.NormalizeDraft(order);
            Assert.Equal("urgent", order.Notes); Assert.Equal(order.OrderDate, order.ExpectedDeliveryDate!.Value);
        }
        [Theory]
        [InlineData(PurchaseOrderStatus.Draft, "Draft")]
        [InlineData(PurchaseOrderStatus.Ordered, "Ordered")]
        [InlineData(PurchaseOrderStatus.PartiallyReceived, "Partially Received")]
        [InlineData(PurchaseOrderStatus.Received, "Received")]
        [InlineData(PurchaseOrderStatus.Cancelled, "Cancelled")]
        [InlineData(PurchaseOrderStatus.Closed, "Closed")]
        public void StatusMappingRoundTrips(PurchaseOrderStatus status, string text)
        { Assert.Equal(text, PurchaseOrderStatusText.ToDatabaseValue(status)); Assert.Equal(status, PurchaseOrderStatusText.FromDatabaseValue(text)); }
        [Fact]
        public void UnknownStatusRejected()
        {
            Assert.Throws<ArgumentException>(() => PurchaseOrderStatusText.FromDatabaseValue("Unknown"));
        }
    }
}
