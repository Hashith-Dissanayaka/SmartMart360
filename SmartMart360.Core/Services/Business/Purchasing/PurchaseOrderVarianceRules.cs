using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class PurchaseOrderVarianceRules
    {
        public static bool NeedsPriceReview(PurchaseOrderItem item)
        {
            return item.ReferencePurchaseCost == 0 || item.OrderPurchaseCost != item.ReferencePurchaseCost;
        }

        public static bool NeedsCreditReview(PurchaseOrder order)
        {
            return !order.DefaultCreditDaysSnapshot.HasValue || order.CreditDays != order.DefaultCreditDaysSnapshot.Value;
        }

        public static bool NeedsReview(PurchaseOrder order)
        {
            if (NeedsCreditReview(order)) return true;
            foreach (PurchaseOrderItem item in order.Items)
                if (NeedsPriceReview(item)) return true;
            return false;
        }

        public static string ValidatePrice(PurchaseOrderItem item)
        {
            if (NeedsPriceReview(item) && PurchaseOrderValidationService.ValidateReason(item.PriceChangeReason) != "")
                return "Enter a price change reason (1–500 characters) for " + item.ProductNameSnapshot + ".";
            if (!NeedsPriceReview(item) && !string.IsNullOrWhiteSpace(item.PriceChangeReason))
                return "Remove the price change reason when the price is unchanged.";
            return "";
        }

        public static string Validate(PurchaseOrder order)
        {
            if (!order.DefaultCreditDaysSnapshot.HasValue)
                return "Default credit terms were not recorded. Edit and save the draft, or return the pending order for correction.";
            if (order.DefaultCreditDaysSnapshot.Value < 0 || order.DefaultCreditDaysSnapshot.Value > 365)
                return "Invalid default credit terms.";
            if (NeedsCreditReview(order) && PurchaseOrderValidationService.ValidateReason(order.CreditTermsChangeReason) != "")
                return "Enter a credit terms change reason (1–500 characters).";
            if (!NeedsCreditReview(order) && !string.IsNullOrWhiteSpace(order.CreditTermsChangeReason))
                return "Remove the credit terms change reason when terms are unchanged.";
            foreach (PurchaseOrderItem item in order.Items)
            {
                string error = ValidatePrice(item);
                if (error != "") return error;
            }
            return "";
        }

        public static string ValidateApproval(PurchaseOrder order, bool accepted)
        {
            string error = Validate(order);
            if (error != "") return error;
            if (NeedsReview(order) && !accepted) return "Explicit Manager acceptance of price and credit changes is required.";
            return "";
        }
    }
}
