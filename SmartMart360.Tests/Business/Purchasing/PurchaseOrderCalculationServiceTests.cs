using System;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class PurchaseOrderCalculationServiceTests
    {
        [Fact]
        public void BulkQuantityCalculated()
        {
            Assert.Equal(100m, PurchaseOrderCalculationService.CalculateBaseQuantity(2m, 50m));
        }
        [Fact]
        public void DecimalQuantityCalculated()
        {
            Assert.Equal(1.875m, PurchaseOrderCalculationService.CalculateBaseQuantity(1.5m, 1.25m));
        }
        [Fact]
        public void ExtraBasePrecisionRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateBaseQuantity(0.001m, 0.001m));
        }
        [Fact]
        public void ZeroQuantityRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateBaseQuantity(0m, 50m));
        }
        [Fact]
        public void NegativeFactorRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateBaseQuantity(1m, -1m));
        }
        [Fact]
        public void InputQuantityPrecisionRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateBaseQuantity(1.0001m, 1m));
        }
        [Fact]
        public void QuantityLimitRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateBaseQuantity(PurchaseOrderCalculationService.MaximumQuantity, 2m));
        }
        [Fact]
        public void LineTotalCalculated()
        {
            Assert.Equal(24000m, PurchaseOrderCalculationService.CalculateLineTotal(2m, 12000m));
        }
        [Fact]
        public void LineTotalRoundsAwayFromZero()
        {
            Assert.Equal(0.02m, PurchaseOrderCalculationService.CalculateLineTotal(0.5m, 0.03m));
        }
        [Fact]
        public void ZeroCostRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateLineTotal(1m, 0m));
        }
        [Fact]
        public void ExtraCostPrecisionRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateLineTotal(1m, 1.001m));
        }
        [Fact]
        public void LineTotalLimitRejected()
        {
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateLineTotal(1001m, PurchaseOrderCalculationService.MaximumPurchaseCost));
        }
        [Fact]
        public void EmptyOrderTotalIsZero()
        {
            Assert.Equal(0m, PurchaseOrderCalculationService.CalculateOrderTotal(new PurchaseOrder().Items));
        }
        [Fact]
        public void OrderTotalIgnoresStaleLineTotals()
        {
            PurchaseOrder order = new PurchaseOrder();
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 2m, OrderPurchaseCost = 12000m, LineTotal = 1m });
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 1m, OrderPurchaseCost = 5250m });
            Assert.Equal(29250m, PurchaseOrderCalculationService.CalculateOrderTotal(order.Items));
        }
        [Fact]
        public void OrderTotalLimitRejected()
        {
            PurchaseOrder order = new PurchaseOrder();
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 1000m, OrderPurchaseCost = PurchaseOrderCalculationService.MaximumPurchaseCost });
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 1000m, OrderPurchaseCost = PurchaseOrderCalculationService.MaximumPurchaseCost });
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.CalculateOrderTotal(order.Items));
        }
        [Fact]
        public void RecalculateUpdatesAllDerivedValues()
        {
            PurchaseOrder order = new PurchaseOrder();
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 2m, ConversionFactor = 50m, OrderPurchaseCost = 12000m });
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 1m, ConversionFactor = 25m, OrderPurchaseCost = 5250m });
            PurchaseOrderCalculationService.RecalculateOrder(order);
            Assert.Equal(100m, order.Items[0].OrderedBaseQuantity);
            Assert.Equal(25m, order.Items[1].OrderedBaseQuantity);
            Assert.Equal(24000m, order.Items[0].LineTotal);
            Assert.Equal(5250m, order.Items[1].LineTotal);
            Assert.Equal(29250m, order.OrderTotal);
        }
        [Fact]
        public void InvalidSecondItemDoesNotChangeFirstItem()
        {
            PurchaseOrder order = new PurchaseOrder();
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 2m, ConversionFactor = 50m, OrderPurchaseCost = 12000m });
            order.Items.Add(new PurchaseOrderItem { OrderedQuantity = 1m, ConversionFactor = 0m, OrderPurchaseCost = 1m });
            Assert.ThrowsAny<ArgumentException>(() => PurchaseOrderCalculationService.RecalculateOrder(order));
            Assert.Equal(0m, order.Items[0].OrderedBaseQuantity);
            Assert.Equal(0m, order.OrderTotal);
        }
        [Fact]
        public void PriceDifferenceCalculated()
        {
            Assert.Equal(2000m, PurchaseOrderCalculationService.CalculatePriceDifference(10000m, 12000m));
        }
        [Fact]
        public void PriceDecreaseCalculated()
        {
            Assert.Equal(-2000m, PurchaseOrderCalculationService.CalculatePriceDifference(12000m, 10000m));
        }
        [Fact]
        public void OrderUnitCostCalculated()
        {
            Assert.Equal(240m, PurchaseOrderCalculationService.CalculateOrderUnitCost(12000m, 50m));
        }
    }
}
