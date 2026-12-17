using System;
using System.Globalization;

namespace SmartMart360.Core.Services.Business.Finance
{
    public static class ExpenseRules
    {
        public const decimal MaximumAmount = 9999999999.99m;

        public static string[] Categories()
        {
            return new[] { "Electricity", "Water", "Rent", "Salaries", "Transport", "Maintenance", "Other" };
        }

        public static string[] PaymentMethods()
        {
            return new[] { "Cash", "Bank Transfer", "Card", "Cheque" };
        }

        public static string Normalize(string? value)
        {
            return (value ?? "").Trim();
        }

        public static bool IsCategory(string? category)
        {
            foreach (string item in Categories())
                if (item == category) return true;
            return false;
        }

        public static bool IsPaymentMethod(string? method)
        {
            foreach (string item in PaymentMethods())
                if (item == method) return true;
            return false;
        }

        public static string ValidateAmount(decimal amount)
        {
            if (amount <= 0 || amount > MaximumAmount)
                return "Amount must be between LKR 0.01 and 9,999,999,999.99.";
            int scale = (decimal.GetBits(amount)[3] >> 16) & 0xFF;
            if (scale > 2) return "Amount must have at most two decimal places.";
            return "";
        }

        // Accept plain decimal input only; no grouping, currency signs or exponent.
        public static string ParseAmount(string? text, out decimal amount)
        {
            amount = 0m;
            string input = Normalize(text);
            if (input.Length == 0) return "Amount is required.";
            int dot = input.IndexOf('.');
            if (dot >= 0 && input.Length - dot - 1 > 2)
                return "Amount must have at most two decimal places.";
            if (!decimal.TryParse(input, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out amount))
                return "Enter a valid amount using a decimal point (e.g. 1250.50).";
            return ValidateAmount(amount);
        }

        // Passing today's date keeps the validation deterministic in unit tests.
        public static string ValidateExpense(string? category, decimal amount, DateTime? expenseDate,
            string? description, string? method, string? reference, DateTime today)
        {
            if (!IsCategory(category)) return "Select a valid expense category.";
            string error = ValidateAmount(amount);
            if (error != "") return error;
            if (!expenseDate.HasValue || expenseDate.Value.Date < new DateTime(1000, 1, 1))
                return "Select a valid expense date.";
            if (expenseDate.Value.Date > today.Date) return "Expense date cannot be in the future.";
            string details = Normalize(description);
            if (details.Length == 0) return "Description is required.";
            if (details.Length > 500) return "Description must not exceed 500 characters.";
            if (!IsPaymentMethod(method)) return "Select a valid payment method.";
            if (Normalize(reference).Length > 100) return "Payment reference must not exceed 100 characters.";
            return "";
        }

        public static string ValidateReason(string? reason)
        {
            string value = Normalize(reason);
            if (value.Length == 0) return "A reason is required.";
            if (value.Length > 500) return "Reason must not exceed 500 characters.";
            return "";
        }
    }
}
