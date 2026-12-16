using System;

namespace SmartMart360.Core.Services.Business.Inventory
{
    public static class StockControlRules
    {
        public static bool CanWrite(string role) => role == "Manager";
        public static bool IsRecallAction(string action) => action == "Recall" || action == "Release recall";

        // Increases are corrections of previous count decreases only, not new receipts.
        public static decimal GetNewQuantity(string action, decimal amount, decimal current, decimal initial,
            decimal correctionAllowance, bool recalled, bool expiryRestricted, bool active, bool allowsDecimal, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
                throw new InvalidOperationException("Enter a reason (1–500 characters).");
            if (IsRecallAction(action))
            {
                if (amount != 0) throw new InvalidOperationException("Recall does not change quantity.");
                if (action == "Recall" && recalled) throw new InvalidOperationException("This batch is already recalled.");
                if (action == "Release recall" && !recalled) throw new InvalidOperationException("This batch is not recalled.");
                return current;
            }
            if (amount <= 0 || decimal.Round(amount, 3) != amount || (!allowsDecimal && decimal.Truncate(amount) != amount))
                throw new InvalidOperationException("Enter a positive quantity in the product base unit, with valid precision.");
            if (action == "Count increase")
            {
                if (recalled || expiryRestricted || !active || amount > correctionAllowance || amount > initial - current)
                    throw new InvalidOperationException("Increase is limited to previous count decreases for this usable batch. New stock must enter through GRN.");
                return current + amount;
            }
            if (action != "Count decrease" && action != "Damaged disposal" && action != "Expired disposal" && action != "Recall disposal")
                throw new InvalidOperationException("Invalid stock action.");
            if (action == "Expired disposal" && !expiryRestricted) throw new InvalidOperationException("Batch is not expiry-restricted.");
            if (action == "Recall disposal" && !recalled) throw new InvalidOperationException("Batch is not recalled.");
            if (amount > current) throw new InvalidOperationException("Quantity exceeds current warehouse stock.");
            return current - amount;
        }
    }
}
