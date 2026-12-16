using System;

namespace SmartMart360.Core.Services.Business.Inventory
{
    public static class SmartRackRules
    {
        public static bool CanAccess(string role) => role == "Manager" || role == "Stock Keeper";
        public static bool CanConfigure(string role) => role == "Manager";
        public static bool ValidQuantity(decimal value, bool allowsDecimal)
        {
            return value > 0 && value <= 999999999999999.999m && decimal.Round(value, 3) == value
                && (allowsDecimal || decimal.Truncate(value) == value);
        }
        public static void ValidateCapacity(decimal capacity, decimal refill, bool allowsDecimal, decimal existing)
        {
            if (!ValidQuantity(capacity, allowsDecimal) || refill < 0 || refill >= capacity ||
                (refill != 0 && !ValidQuantity(refill, allowsDecimal)) || capacity < existing)
                throw new ArgumentException("Capacity must be positive, at least current stock, and refill level must be below capacity. Use valid base-unit quantities.");
        }
        public static void ValidateTransfer(decimal quantity, bool allowsDecimal, decimal source, decimal space, bool toRack)
        {
            if (!ValidQuantity(quantity, allowsDecimal)) throw new ArgumentException("Enter a positive quantity with valid base-unit precision (maximum 3 decimal places).");
            if (quantity > source) throw new ArgumentException("Insufficient source stock.");
            if (toRack && quantity > space) throw new ArgumentException("Quantity exceeds rack capacity.");
        }
        public static void ValidateProductChange(int previousProduct, int newProduct, decimal physical)
        {
            if (previousProduct != newProduct && physical != 0)
                throw new ArgumentException("Return all physical stock (including restricted batches) before changing the product.");
        }
        public static decimal MaxFill(decimal space, decimal warehouseUsable, bool allowsDecimal)
        {
            decimal limit = Math.Max(0, Math.Min(space, warehouseUsable));
            return allowsDecimal ? decimal.Truncate(limit * 1000m) / 1000m : decimal.Truncate(limit);
        }
        public static decimal SuggestedRefill(decimal capacity, bool allowsDecimal)
        {
            if (!ValidQuantity(capacity, allowsDecimal)) throw new ArgumentException("Enter a valid maximum capacity first.");
            return MaxFill(capacity, capacity / 4m, allowsDecimal);
        }
        public static string Status(bool active, bool productActive, decimal physical, decimal usable, decimal refill)
        {
            if (!active) return "Inactive";
            if (!productActive) return "Product inactive";
            if (physical > usable) return "Restricted stock";
            if (physical == 0) return "Empty";
            if (usable <= refill) return "Refill required";
            return "Ready";
        }
    }
}
