using System;
using System.Collections.Generic;
using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class PurchaseOrderValidationService
    {
        // Empty string = valid. Repository/service must verify trusted IDs and snapshots.
        public static string ValidateItem(PurchaseOrderItem? item)
        {
            if (item == null) return "Order item is required.";
            if (item.ProductId <= 0) return "Select a product.";
            if (item.PurchaseUnitId <= 0) return "Select a purchase configuration.";
            if (!ValidRequiredText(item.ProductNameSnapshot, 150)) return "Invalid product name snapshot.";
            if (!ValidRequiredText(item.BarcodeSnapshot, 80)) return "Invalid barcode snapshot.";
            if (!ValidRequiredText(item.PurchaseUnitSnapshot, 50)) return "Invalid purchase unit snapshot.";
            if (!ValidRequiredText(item.BaseUnitSnapshot, 50)) return "Invalid base unit snapshot.";
            if (!PurchaseOrderCalculationService.IsValidPositiveQuantity(item.ConversionFactor))
                return "Invalid conversion factor.";
            if (!PurchaseOrderCalculationService.IsValidPositiveQuantity(item.OrderedQuantity))
                return "Enter a positive order quantity with at most three decimal places.";
            if (!item.PurchaseAllowsDecimal && item.OrderedQuantity != decimal.Truncate(item.OrderedQuantity))
                return "The purchase quantity must be a whole number.";
            if (!PurchaseOrderCalculationService.IsValidPurchaseCost(item.ReferencePurchaseCost))
                return "Invalid reference purchase cost.";
            if (!PurchaseOrderCalculationService.IsValidPurchaseCost(item.OrderPurchaseCost) || item.OrderPurchaseCost <= 0)
                return "Enter a positive purchase cost with at most two decimal places.";
            try
            {
                decimal baseQuantity = PurchaseOrderCalculationService.CalculateBaseQuantity(item.OrderedQuantity, item.ConversionFactor);
                if (!item.BaseAllowsDecimal && baseQuantity != decimal.Truncate(baseQuantity))
                    return "The converted base quantity must be a whole number.";
                PurchaseOrderCalculationService.CalculateLineTotal(item.OrderedQuantity, item.OrderPurchaseCost);
            }
            catch (ArgumentException)
            {
                return "Calculated quantity or cost exceeds the supported precision or range.";
            }
            catch (OverflowException)
            {
                return "Calculated quantity or cost exceeds the supported range.";
            }
            return "";
        }

        // Validate inputs, then call RecalculateOrder before saving. Empty drafts are allowed.
        public static string ValidateDraft(PurchaseOrder? order)
        {
            if (order == null) return "Purchase order is required.";
            if (!PurchaseOrderApprovalRules.IsEditableStatus(order.Status)) return "Only draft or returned orders can be edited.";
            return ValidateOrderContent(order);
        }

        private static string ValidateOrderContent(PurchaseOrder order)
        {
            if (order.SupplierId <= 0) return "Select a supplier.";
            if (!ValidRequiredText(order.SupplierNameSnapshot, 150)) return "Invalid supplier name snapshot.";
            if (order.CreatedBy <= 0) return "A valid creator is required.";
            if (order.PurchaseOrderId > 0 && !ValidRequiredText(order.PoNumber, 30)) return "Invalid PO number.";
            if (order.PoNumber != null && order.PoNumber.Length > 30) return "PO number must not exceed 30 characters.";
            if (order.OrderDate.Year < 1000) return "Invalid order date.";
            if (order.ExpectedDeliveryDate.HasValue && order.ExpectedDeliveryDate.Value.Date < order.OrderDate.Date)
                return "Expected delivery date cannot be before the order date.";
            string creditError = SupplierValidationService.ValidateCreditDays(order.CreditDays);
            if (creditError != "") return creditError;
            if (order.Notes != null && order.Notes.Trim().Length > 500) return "Notes must not exceed 500 characters.";
            HashSet<int> configurations = new HashSet<int>();
            foreach (PurchaseOrderItem item in order.Items)
            {
                string error = ValidateItem(item);
                if (error != "") return error;
                if (!configurations.Add(item.PurchaseUnitId))
                    return "This purchase configuration already exists in the order. Edit its quantity instead.";
            }
            try
            {
                PurchaseOrderCalculationService.CalculateOrderTotal(order.Items);
            }
            catch (ArgumentException)
            {
                return "Order total exceeds the supported range.";
            }
            catch (OverflowException)
            {
                return "Order total exceeds the supported range.";
            }
            return "";
        }

        public static string ValidateForConfirmation(PurchaseOrder? order)
        {
            if (order == null) return "Purchase order is required.";
            if (!PurchaseOrderApprovalRules.IsEditableStatus(order.Status) && order.Status != PurchaseOrderStatus.PendingApproval)
                return "This order cannot be submitted or approved.";
            string error = ValidateOrderContent(order);
            if (error != "") return error;
            if (order.Items.Count == 0) return "Add at least one item before confirming the order.";
            return "";
        }

        // Manual actions only. Receiving statuses are controlled by the future GRN transaction.
        // hasAcceptedGoods must be read from the database, not provided by the UI.
        public static string ValidateManualTransition(PurchaseOrderStatus current, PurchaseOrderStatus target,
            bool hasAcceptedGoods, string? reason = null)
        {
            if (target == PurchaseOrderStatus.Ordered && (current == PurchaseOrderStatus.Draft || current == PurchaseOrderStatus.PendingApproval) && !hasAcceptedGoods)
                return ""; // Also call ValidateForConfirmation.
            if (target == PurchaseOrderStatus.Cancelled &&
                (IsPreOrder(current) || current == PurchaseOrderStatus.Ordered) && !hasAcceptedGoods)
                return ValidateReason(reason);
            if (target == PurchaseOrderStatus.PendingApproval && PurchaseOrderApprovalRules.IsEditableStatus(current) && !hasAcceptedGoods)
                return "";
            if ((target == PurchaseOrderStatus.Returned || target == PurchaseOrderStatus.Rejected) && current == PurchaseOrderStatus.PendingApproval && !hasAcceptedGoods)
                return ValidateReason(reason);
            if (target == PurchaseOrderStatus.Closed && current == PurchaseOrderStatus.PartiallyReceived && hasAcceptedGoods)
                return ValidateReason(reason);
            return "This purchase order status change is not allowed.";
        }

        private static bool IsPreOrder(PurchaseOrderStatus status)
        {
            return PurchaseOrderApprovalRules.IsEditableStatus(status) || status == PurchaseOrderStatus.PendingApproval;
        }

        public static string ValidateReason(string? reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return "A reason is required.";
            if (reason.Trim().Length > 500) return "Reason must not exceed 500 characters.";
            return "";
        }

        public static void NormalizeDraft(PurchaseOrder order)
        {
            ArgumentNullException.ThrowIfNull(order);
            if (string.IsNullOrWhiteSpace(order.Notes)) order.Notes = null;
            else order.Notes = order.Notes.Trim();
            if (order.ExpectedDeliveryDate.HasValue)
                order.ExpectedDeliveryDate = order.ExpectedDeliveryDate.Value.Date;
            // Source snapshots and generated PO number are populated by the data service.
        }

        private static bool ValidRequiredText(string? value, int maximum)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= maximum;
        }
    }
}
