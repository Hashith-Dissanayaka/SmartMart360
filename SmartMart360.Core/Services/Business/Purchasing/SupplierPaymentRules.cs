using System;
using System.Collections.Generic;
using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class SupplierPaymentRules
    {
        public static bool CanAccess(string role) => role == "Manager";
        public static string Reference(string? value)
        {
            string result = (value ?? "").Trim();
            if (result.Length == 0 || result.Length > 100)
                throw new InvalidOperationException("Enter a reference of 1–100 characters.");
            return result;
        }
        public static void CheckMoney(decimal value)
        {
            if (value <= 0 || value > 9999999999999999.99m || decimal.Round(value, 2) != value)
                throw new InvalidOperationException("Enter a positive amount with at most two decimal places.");
        }
        public static DateTime ValidateInvoice(IReadOnlyList<BillableReceipt> receipts, string reference,
            DateTime invoiceDate, decimal invoiceTotal, DateTime today)
        {
            reference = Reference(reference);
            CheckMoney(invoiceTotal);
            if (invoiceDate.Date > today.Date || invoiceDate.Year < 1900)
                throw new InvalidOperationException("Enter a valid invoice date, not in the future.");
            if (receipts.Count == 0) throw new InvalidOperationException("Select at least one completed GRN.");
            var first = receipts[0];
            var ids = new HashSet<int>();
            decimal total = 0;
            foreach (var receipt in receipts)
            {
                if (receipt.GrnId <= 0 || !ids.Add(receipt.GrnId) || receipt.AcceptedTotal <= 0)
                    throw new InvalidOperationException("Select distinct GRNs with accepted goods.");
                if (receipt.SupplierId != first.SupplierId)
                    throw new InvalidOperationException("Select GRNs from one supplier only.");
                if (receipt.CreditDays != first.CreditDays || receipt.CreditDays < 0 || receipt.CreditDays > 365)
                    throw new InvalidOperationException("GRNs must have the same agreed credit terms (0–365 days).");
                if (!string.IsNullOrWhiteSpace(receipt.InvoiceReference) &&
                    !string.Equals(receipt.InvoiceReference.Trim(), reference, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Invoice number must match the reference recorded on each GRN.");
                total += receipt.AcceptedTotal;
            }
            if (total != invoiceTotal)
                throw new InvalidOperationException("Invoice amount must match the accepted goods total. Resolve any discrepancy first.");
            return invoiceDate.Date.AddDays(first.CreditDays);
        }
        public static void ValidatePayment(SupplierInvoice invoice, decimal amount, string reference,
            string method, DateTime date, DateTime today)
        {
            Reference(reference); CheckMoney(amount);
            if (method != "Cash" && method != "Bank Transfer" && method != "Cheque" && method != "Card")
                throw new InvalidOperationException("Select a valid payment method.");
            if (date.Date < invoice.InvoiceDate.Date || date.Date > today.Date)
                throw new InvalidOperationException("Payment date must be on or after invoice date and not in the future.");
            if (amount > invoice.Outstanding)
                throw new InvalidOperationException("Payment exceeds the remaining invoice balance. Refresh and check the amount.");
        }
    }
}
