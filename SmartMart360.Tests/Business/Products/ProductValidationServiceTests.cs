using SmartMart360.Core.Models.Business.Products;
using SmartMart360.Core.Services.Business.Products;
using Xunit;

namespace SmartMart360.Tests.Business.Products
{
    public class ProductValidationServiceTests
    {
        private Product CreateProduct()
        {
            return new Product { ProductName = "Sugar", Barcode = "000123", CategoryId = 1, BaseUnitId = 1, SellingPrice = 240m, ReferenceUnitCost = 200m };
        }

        [Fact] public void ValidUnbrandedProductAccepted() { Assert.Equal("", ProductValidationService.ValidateProduct(CreateProduct(), true)); }
        [Fact] public void EmptyNameRejected() { Product p = CreateProduct(); p.ProductName = " "; Assert.NotEqual("", ProductValidationService.ValidateProduct(p, true)); }
        [Fact] public void EmptyBarcodeRejected() { Product p = CreateProduct(); p.Barcode = ""; Assert.NotEqual("", ProductValidationService.ValidateProduct(p, true)); }
        [Fact] public void ZeroPriceRejected() { Product p = CreateProduct(); p.SellingPrice = 0; Assert.NotEqual("", ProductValidationService.ValidateProduct(p, true)); }
        [Fact] public void FractionalPieceMinimumRejected() { Product p = CreateProduct(); p.MinimumStockLevel = 1.5m; Assert.NotEqual("", ProductValidationService.ValidateProduct(p, false)); }
        [Fact] public void FractionalKgMinimumAccepted() { Product p = CreateProduct(); p.MinimumStockLevel = 1.5m; Assert.Equal("", ProductValidationService.ValidateProduct(p, true)); }
        [Fact] public void ExcessPricePrecisionRejected() { Product p = CreateProduct(); p.SellingPrice = 1.001m; Assert.NotEqual("", ProductValidationService.ValidateProduct(p, true)); }
        [Fact] public void ValidSackAccepted() { Assert.Equal("", ProductValidationService.ValidatePurchaseUnit(new ProductPurchaseUnit { UnitId = 1, BaseQuantity = 50m, ReferencePurchaseCost = 10000m }, true)); }
        [Fact] public void ZeroFactorRejected() { Assert.NotEqual("", ProductValidationService.ValidatePurchaseUnit(new ProductPurchaseUnit { UnitId = 1, BaseQuantity = 0m }, true)); }
        [Fact] public void FractionalPieceConversionRejected() { Assert.NotEqual("", ProductValidationService.ValidatePurchaseUnit(new ProductPurchaseUnit { UnitId = 1, BaseQuantity = 1.5m }, false)); }
        [Fact] public void FractionalKgAccepted() { Assert.Equal("", ProductValidationService.ValidateQuantity(0.750m, true)); }
        [Fact] public void FractionalPacketRejected() { Assert.NotEqual("", ProductValidationService.ValidateQuantity(0.750m, false)); }
        [Fact] public void QuickPricingAllowsZeroReferenceCost() { Assert.Equal("", ProductValidationService.ValidatePricing(0m, 250m)); }
        [Fact] public void QuickPricingRejectsNegativeCost() { Assert.NotEqual("", ProductValidationService.ValidatePricing(-1m, 250m)); }
        [Fact] public void QuickPricingRejectsZeroPrice() { Assert.NotEqual("", ProductValidationService.ValidatePricing(200m, 0m)); }
        [Fact] public void QuickPricingRejectsExcessCostPrecision() { Assert.NotEqual("", ProductValidationService.ValidatePricing(200.0000001m, 250m)); }
        [Fact] public void PriceReasonRequired() { Assert.NotEqual("", ProductValidationService.ValidatePriceChangeReason("   ")); }
        [Fact] public void PriceReasonLengthLimited() { Assert.NotEqual("", ProductValidationService.ValidatePriceChangeReason(new string('x', 251))); }
        [Fact] public void ValidPriceReasonAccepted() { Assert.Equal("", ProductValidationService.ValidatePriceChangeReason("Supplier cost increase")); }
    }
}
