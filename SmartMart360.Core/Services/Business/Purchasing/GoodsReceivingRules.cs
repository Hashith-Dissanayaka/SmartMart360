using System;
using System.Collections.Generic;
using System.Linq;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Products;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class GoodsReceivingRules
    {
        public static bool CanAccess(string role) => role == "Manager" || role == "Stock Keeper";
        public static bool CanEdit(string role, int userId, GoodsReceivedNote note) =>
            userId > 0 && note.Status == "Draft" && (role == "Manager" || (role == "Stock Keeper" && note.CreatedBy == userId));
        public static bool CanReceive(PurchaseOrderStatus status) => status == PurchaseOrderStatus.Ordered || status == PurchaseOrderStatus.PartiallyReceived;
        public static bool HasVariance(IEnumerable<GoodsReceivedItem> items) => items.Any(x => x.AcceptedQuantity > 0 && x.ActualPurchaseCost != x.ApprovedPurchaseCost);
        public static void CheckText(string? value, int max, string label, bool required = false)
        {
            if (required && string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException(label + " is required.");
            if ((value?.Trim().Length ?? 0) > max) throw new InvalidOperationException(label + " is too long.");
        }
        public static void ValidateHeader(GoodsReceivedNote note, DateTime orderDate, DateTime today)
        {
            CheckText(note.DeliveryReference, 100, "Delivery reference", true);
            CheckText(note.InvoiceNumber, 100, "Invoice number");
            CheckText(note.Notes, 500, "Notes");
            if (note.ReceivedDate.Date < orderDate.Date || note.ReceivedDate.Date > today.Date)
                throw new InvalidOperationException("Received date must be between order date and today.");
            if (note.Items.Count == 0) throw new InvalidOperationException("Add at least one received batch.");
        }
        public static decimal ValidateItems(GoodsReceivedNote note, IReadOnlyList<ReceiptOrderLine> orderLines, DateTime today, bool confirming)
        {
            var lines = orderLines.ToDictionary(x => x.OrderItem.PurchaseOrderItemId);
            var accepted = new Dictionary<int, decimal>();
            decimal total = 0;
            foreach (var row in note.Items)
            {
                if (!lines.TryGetValue(row.PurchaseOrderItemId, out var line)) throw new InvalidOperationException("A receipt item does not belong to the selected order.");
                var item = line.OrderItem;
                row.ProductId = item.ProductId;
                row.ProductName = item.ProductNameSnapshot;
                row.BaseUnit = item.BaseUnitSnapshot;
                row.PurchaseUnit = item.PurchaseUnitSnapshot;
                row.ConversionFactor = item.ConversionFactor;
                row.ApprovedPurchaseCost = item.OrderPurchaseCost;
                string prefix = row.ProductName + ": ";
                if (!PurchaseOrderCalculationService.IsValidPositiveQuantity(row.ReceivedQuantity) || row.RejectedQuantity < 0 || row.RejectedQuantity > row.ReceivedQuantity || decimal.Round(row.RejectedQuantity, 3) != row.RejectedQuantity)
                    throw new InvalidOperationException(prefix + "invalid received or rejected base quantity.");
                if (!item.BaseAllowsDecimal && (decimal.Truncate(row.ReceivedQuantity) != row.ReceivedQuantity || decimal.Truncate(row.RejectedQuantity) != row.RejectedQuantity))
                    throw new InvalidOperationException(prefix + "whole base units required.");
                CheckText(row.SupplierBatchNumber, 100, "Batch number");
                CheckText(row.RejectionReason, 500, "Rejection reason", row.RejectedQuantity > 0);
                CheckText(row.PriceChangeReason, 500, "Price change reason", row.AcceptedQuantity > 0 && row.ActualPurchaseCost != item.OrderPurchaseCost);
                if (!PurchaseOrderCalculationService.IsValidPurchaseCost(row.ActualPurchaseCost) || row.ActualPurchaseCost <= 0)
                    throw new InvalidOperationException(prefix + "actual purchase cost must be positive and use at most 2 decimals.");
                if (row.ExpiryDate.HasValue && row.ExpiryDate.Value.Year < 1000) throw new InvalidOperationException(prefix + "expiry date is outside the supported database date range.");
                if (row.AcceptedQuantity > 0 && line.TracksExpiry && !row.ExpiryDate.HasValue)
                    throw new InvalidOperationException(prefix + "expiry date is required for accepted goods.");
                if (row.AcceptedQuantity > 0 && row.ExpiryDate.HasValue && row.ExpiryDate.Value.Date <= (confirming ? today.Date : note.ReceivedDate.Date))
                    throw new InvalidOperationException(prefix + "expired goods must be rejected, not accepted.");
                decimal prior = accepted.GetValueOrDefault(row.PurchaseOrderItemId);
                decimal next = prior + row.AcceptedQuantity;
                if (next > line.Remaining) throw new InvalidOperationException(prefix + "accepted quantity exceeds remaining order quantity. Reject excess or arrange another approved PO.");
                accepted[row.PurchaseOrderItemId] = next;
                row.ActualUnitCost = ProductPricingService.CalculateUnitCost(row.ActualPurchaseCost, item.ConversionFactor);
                if (row.ActualUnitCost <= 0 || row.ActualUnitCost > 999999999999999999.999999m) throw new InvalidOperationException(prefix + "unit cost outside supported precision.");
                try { row.LineTotal = decimal.Round(row.AcceptedQuantity * row.ActualPurchaseCost / item.ConversionFactor, 2, MidpointRounding.AwayFromZero); }
                catch (OverflowException) { throw new InvalidOperationException(prefix + "line total too large."); }
                if (row.LineTotal > PurchaseOrderCalculationService.MaximumTotal || (row.AcceptedQuantity > 0 && row.LineTotal <= 0)) throw new InvalidOperationException(prefix + "line total outside supported range.");
                total += row.LineTotal;
                if (total > PurchaseOrderCalculationService.MaximumTotal) throw new InvalidOperationException("GRN total exceeds supported amount.");
            }
            return total;
        }
        public static PurchaseOrderStatus StatusAfterReceipt(IReadOnlyList<ReceiptOrderLine> lines, IEnumerable<GoodsReceivedItem> items)
        {
            var quantities = items.GroupBy(x => x.PurchaseOrderItemId).ToDictionary(x => x.Key, x => x.Sum(y => y.AcceptedQuantity));
            if (lines.Count > 0 && lines.All(x => x.PreviouslyAccepted + quantities.GetValueOrDefault(x.OrderItem.PurchaseOrderItemId) == x.OrderItem.OrderedBaseQuantity)) return PurchaseOrderStatus.Received;
            return lines.Any(x => x.PreviouslyAccepted + quantities.GetValueOrDefault(x.OrderItem.PurchaseOrderItemId) > 0) ? PurchaseOrderStatus.PartiallyReceived : PurchaseOrderStatus.Ordered;
        }
        public static void RequireConfirmationRole(string role, GoodsReceivedNote note, bool acceptVariance)
        {
            if (!CanAccess(role)) throw new InvalidOperationException("No GRN access.");
            if (HasVariance(note.Items) && (role != "Manager" || !acceptVariance)) throw new InvalidOperationException("A Manager must review and explicitly accept purchase price changes before confirmation.");
        }
    }
}
