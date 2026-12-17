using System;

namespace SmartMart360.Core.Services.Business.Products
{
    public static class ProductPricingService
    {
        public static decimal ConvertToBaseQuantity(decimal purchaseQuantity, decimal conversionFactor)
        {
            if (purchaseQuantity <= 0 || conversionFactor <= 0)
                throw new ArgumentOutOfRangeException(nameof(purchaseQuantity), "Quantity and conversion factor must be positive.");
            decimal result = purchaseQuantity * conversionFactor;
            if (result > 999999999999999.999m || decimal.Round(result, 3) != result)
                throw new ArgumentOutOfRangeException(nameof(purchaseQuantity), "Converted quantity exceeds stock precision or capacity.");
            return result;
        }

        public static decimal CalculateUnitCost(decimal purchaseCost, decimal conversionFactor)
        {
            if (purchaseCost < 0 || conversionFactor <= 0)
                throw new ArgumentOutOfRangeException(nameof(purchaseCost), "Cost must be non-negative and conversion factor positive.");
            return decimal.Round(purchaseCost / conversionFactor, 6, MidpointRounding.AwayFromZero);
        }

        public static decimal CalculateSellingPrice(decimal unitCost, decimal markupPercent)
        {
            if (unitCost <= 0 || markupPercent < 0)
                throw new ArgumentOutOfRangeException(nameof(unitCost), "Cost must be positive and markup non-negative.");
            decimal price = decimal.Round(unitCost * (1 + markupPercent / 100), 2, MidpointRounding.AwayFromZero);
            if (price <= 0 || price > 9999999999999.99m)
                throw new ArgumentOutOfRangeException(nameof(markupPercent), "Calculated selling price is outside the supported range.");
            return price;
        }

        public static decimal CalculateEstimatedProfit(decimal unitCost, decimal sellingPrice)
        {
            ValidatePrices(unitCost, sellingPrice);
            return sellingPrice - unitCost;
        }

        public static decimal CalculateMarginPercent(decimal unitCost, decimal sellingPrice)
        {
            ValidatePrices(unitCost, sellingPrice);
            return decimal.Round((sellingPrice - unitCost) / sellingPrice * 100, 2, MidpointRounding.AwayFromZero);
        }

        public static decimal? CalculateMarkupPercent(decimal unitCost, decimal sellingPrice)
        {
            ValidatePrices(unitCost, sellingPrice);
            if (unitCost == 0)
                return null;
            return decimal.Round((sellingPrice - unitCost) / unitCost * 100, 2, MidpointRounding.AwayFromZero);
        }

        public static decimal CalculateRetailTotal(decimal quantity, decimal sellingPrice)
        {
            if (quantity <= 0 || sellingPrice <= 0)
                throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity and selling price must be positive.");
            return decimal.Round(quantity * sellingPrice, 2, MidpointRounding.AwayFromZero);
        }

        private static void ValidatePrices(decimal unitCost, decimal sellingPrice)
        {
            if (unitCost < 0 || sellingPrice <= 0)
                throw new ArgumentOutOfRangeException(nameof(unitCost), "Cost must be non-negative and selling price positive.");
        }
    }
}
