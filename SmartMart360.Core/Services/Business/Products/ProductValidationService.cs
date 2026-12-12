using System;
using SmartMart360.Core.Models.Business.Products;

namespace SmartMart360.Core.Services.Business.Products
{
    public static class ProductValidationService
    {
        public static string ValidateProduct(Product product, bool allowsDecimal)
        {
            if (string.IsNullOrWhiteSpace(product.ProductName) || product.ProductName.Trim().Length > 150)
                return "Enter a product name of up to 150 characters.";
            if (string.IsNullOrWhiteSpace(product.Barcode) || product.Barcode.Trim().Length > 80)
                return "Enter a barcode of up to 80 characters.";
            if (product.CategoryId <= 0 || product.BaseUnitId <= 0)
                return "Select a category and base unit.";
            if (product.BrandId.HasValue && product.BrandId.Value <= 0)
                return "Select a valid brand or leave it empty.";
            if (product.Description != null && product.Description.Trim().Length > 500)
                return "Description must not exceed 500 characters.";
            string priceError = ValidatePricing(product.ReferenceUnitCost, product.SellingPrice);
            if (priceError != "") return priceError;
            if (!FitsDecimal(product.MinimumStockLevel, 999999999999999.999m, 3))
                return "Enter a valid minimum stock level (up to 3 decimal places).";
            if (!allowsDecimal && decimal.Truncate(product.MinimumStockLevel) != product.MinimumStockLevel)
                return "Minimum stock must be a whole number for this unit.";
            if (product.ProductImage != null && (product.ProductImage.Length == 0 || product.ProductImage.Length > 2 * 1024 * 1024))
                return "Product image must be between 1 byte and 2 MB.";
            return "";
        }

        public static string ValidatePricing(decimal cost, decimal price)
        {
            if (!FitsDecimal(cost, 999999999999.999999m, 6))
                return "Enter a valid reference unit cost (up to 6 decimal places).";
            if (price <= 0 || !FitsDecimal(price, 9999999999999.99m, 2))
                return "Enter a positive selling price (up to 2 decimal places).";
            return "";
        }

        public static string ValidatePriceChangeReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 250)
                return "Enter a price change reason of up to 250 characters.";
            return "";
        }

        public static string ValidatePurchaseUnit(ProductPurchaseUnit purchaseUnit, bool baseAllowsDecimal)
        {
            if (purchaseUnit.UnitId <= 0)
                return "Select a purchase unit.";
            if (purchaseUnit.BaseQuantity <= 0 || !FitsDecimal(purchaseUnit.BaseQuantity, 999999999999999.999m, 3))
                return "Enter a positive conversion factor (up to 3 decimal places).";
            if (!baseAllowsDecimal && decimal.Truncate(purchaseUnit.BaseQuantity) != purchaseUnit.BaseQuantity)
                return "Conversion factor must be a whole number for this base unit.";
            if (!FitsDecimal(purchaseUnit.ReferencePurchaseCost, 9999999999999.99m, 2))
                return "Enter a valid purchase cost (up to 2 decimal places).";
            if (ProductPricingService.CalculateUnitCost(purchaseUnit.ReferencePurchaseCost, purchaseUnit.BaseQuantity) > 999999999999.999999m)
                return "Converted reference unit cost is too large.";
            return "";
        }

        public static string ValidateQuantity(decimal quantity, bool allowsDecimal)
        {
            if (quantity <= 0 || !FitsDecimal(quantity, 999999999999999.999m, 3))
                return "Enter a positive quantity (up to 3 decimal places).";
            if (!allowsDecimal && decimal.Truncate(quantity) != quantity)
                return "Quantity must be a whole number for this unit.";
            return "";
        }

        private static bool FitsDecimal(decimal value, decimal maximum, int places)
        {
            return value >= 0 && value <= maximum && decimal.Round(value, places) == value;
        }
    }
}
