using System;
using SmartMart360.Core.Services.Business.Products;
using Xunit;

namespace SmartMart360.Tests.Business.Products
{
    public class ProductPricingServiceTests
    {
        [Fact] public void ConvertsFiftyKgSacks() { Assert.Equal(100m, ProductPricingService.ConvertToBaseQuantity(2m, 50m)); }
        [Fact] public void ConvertsTwentyFiveKgSacks() { Assert.Equal(50m, ProductPricingService.ConvertToBaseQuantity(2m, 25m)); }
        [Fact] public void CalculatesCostPerKg() { Assert.Equal(200m, ProductPricingService.CalculateUnitCost(10000m, 50m)); }
        [Fact] public void CalculatesAlternativeCost() { Assert.Equal(204m, ProductPricingService.CalculateUnitCost(5100m, 25m)); }
        [Fact] public void CalculatesMarkupPrice() { Assert.Equal(240m, ProductPricingService.CalculateSellingPrice(200m, 20m)); }
        [Fact] public void CalculatesRetailTotal() { Assert.Equal(180m, ProductPricingService.CalculateRetailTotal(0.750m, 240m)); }
        [Fact] public void CalculatesLoss() { Assert.Equal(-20m, ProductPricingService.CalculateEstimatedProfit(200m, 180m)); }
        [Fact] public void CalculatesMargin() { Assert.Equal(16.67m, ProductPricingService.CalculateMarginPercent(200m, 240m)); }
        [Fact] public void CalculatesMarkup() { Assert.Equal((decimal?)20m, ProductPricingService.CalculateMarkupPercent(200m, 240m)); }
        [Fact] public void ZeroCostMarkupIsUndefined() { Assert.Null(ProductPricingService.CalculateMarkupPercent(0m, 240m)); }
        [Fact] public void ZeroFactorRejected() { Assert.Throws<ArgumentOutOfRangeException>(() => ProductPricingService.CalculateUnitCost(100m, 0m)); }
        [Fact] public void ExcessQuantityPrecisionRejected() { Assert.Throws<ArgumentOutOfRangeException>(() => ProductPricingService.ConvertToBaseQuantity(0.001m, 0.001m)); }
        [Fact] public void MoneyRoundsAwayFromZero() { Assert.Equal(1.01m, ProductPricingService.CalculateRetailTotal(0.5m, 2.01m)); }
    }
}
