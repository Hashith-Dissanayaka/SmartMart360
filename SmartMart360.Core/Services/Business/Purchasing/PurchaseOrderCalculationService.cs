using System;
using System.Collections.Generic;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Products;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class PurchaseOrderCalculationService
    {
        public const decimal MaximumQuantity = 999999999999999.999m;
        public const decimal MaximumPurchaseCost = 9999999999999.99m;
        public const decimal MaximumTotal = 9999999999999999.99m;

        public static bool IsValidPositiveQuantity(decimal value)
        {
            return value > 0 && value <= MaximumQuantity && decimal.Round(value, 3) == value;
        }

        public static bool IsValidPurchaseCost(decimal value)
        {
            return value >= 0 && value <= MaximumPurchaseCost && decimal.Round(value, 2) == value;
        }

        public static decimal CalculateBaseQuantity(decimal quantity, decimal factor)
        {
            if (!IsValidPositiveQuantity(quantity) || !IsValidPositiveQuantity(factor))
                throw new ArgumentException("Quantity and conversion factor must be positive and within three decimal places.");
            // Reuse the existing Product service. Do not silently round stock quantities.
            return ProductPricingService.ConvertToBaseQuantity(quantity, factor);
        }

        public static decimal CalculateLineTotal(decimal quantity, decimal purchaseCost)
        {
            if (!IsValidPositiveQuantity(quantity))
                throw new ArgumentException("Invalid order quantity.");
            if (!IsValidPurchaseCost(purchaseCost) || purchaseCost <= 0)
                throw new ArgumentException("Order purchase cost must be positive and within two decimal places.");
            decimal result = decimal.Round(quantity * purchaseCost, 2, MidpointRounding.AwayFromZero);
            if (result > MaximumTotal)
                throw new ArgumentException("Line total exceeds the supported amount.");
            return result;
        }

        public static decimal CalculateOrderTotal(IEnumerable<PurchaseOrderItem> items)
        {
            ArgumentNullException.ThrowIfNull(items);
            decimal total = 0;
            foreach (PurchaseOrderItem item in items)
            {
                ArgumentNullException.ThrowIfNull(item);
                // Never trust a line total received from the UI.
                total += CalculateLineTotal(item.OrderedQuantity, item.OrderPurchaseCost);
                if (total > MaximumTotal)
                    throw new ArgumentException("Order total exceeds the supported amount.");
            }
            return total;
        }

        public static decimal CalculatePriceDifference(decimal referenceCost, decimal orderCost)
        {
            if (!IsValidPurchaseCost(referenceCost) || !IsValidPurchaseCost(orderCost) || orderCost <= 0)
                throw new ArgumentException("Invalid purchase cost.");
            return orderCost - referenceCost;
        }

        public static decimal CalculateOrderUnitCost(decimal purchaseCost, decimal conversionFactor)
        {
            if (!IsValidPurchaseCost(purchaseCost) || purchaseCost <= 0 || !IsValidPositiveQuantity(conversionFactor))
                throw new ArgumentException("Invalid order cost or conversion factor.");
            // Display estimate only: GRN calculates actual batch cost later.
            return ProductPricingService.CalculateUnitCost(purchaseCost, conversionFactor);
        }

        public static void RecalculateOrder(PurchaseOrder order)
        {
            ArgumentNullException.ThrowIfNull(order);
            // Check all calculations before changing any derived values.
            decimal total = CalculateOrderTotal(order.Items);
            foreach (PurchaseOrderItem item in order.Items)
            {
                CalculateBaseQuantity(item.OrderedQuantity, item.ConversionFactor);
            }
            foreach (PurchaseOrderItem item in order.Items)
            {
                item.OrderedBaseQuantity = CalculateBaseQuantity(item.OrderedQuantity, item.ConversionFactor);
                item.LineTotal = CalculateLineTotal(item.OrderedQuantity, item.OrderPurchaseCost);
            }
            order.OrderTotal = total;
        }
    }
}
