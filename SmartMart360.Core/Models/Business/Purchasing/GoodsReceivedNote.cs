using System;
using System.Collections.Generic;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class GoodsReceivedNote
    {
        public int GrnId { get; set; }
        public string GrnNumber { get; set; } = "";
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = "";
        public string SupplierName { get; set; } = "";
        public string DeliveryReference { get; set; } = "";
        public string? InvoiceNumber { get; set; }
        public DateTime ReceivedDate { get; set; } = DateTime.Today;
        public string? Notes { get; set; }
        public string Status { get; set; } = "Draft";
        public decimal AcceptedTotal { get; set; }
        public int CreditDays { get; set; }
        public int CreatedBy { get; set; }
        public string CreatorName { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public int? ConfirmedBy { get; set; }
        public string? ConfirmerName { get; set; }
        public DateTime? ConfirmedAt { get; set; }
        public string? CancellationReason { get; set; }
        public string? CancelledByName { get; set; }
        public DateTime? CancelledAt { get; set; }
        public bool PriceReviewRequired { get; set; }
        public int Revision { get; set; }
        public List<GoodsReceivedItem> Items { get; } = new();
    }

    // One row represents one received batch; quantities are always BASE units.
    public class GoodsReceivedItem
    {
        public int GrnItemId { get; set; }
        public int? StockBatchId { get; set; }
        public int PurchaseOrderItemId { get; set; }
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "";
        public string BaseUnit { get; set; } = "";
        public string PurchaseUnit { get; set; } = "";
        public decimal ConversionFactor { get; set; }
        public decimal ApprovedPurchaseCost { get; set; }
        public decimal ReceivedQuantity { get; set; }
        public decimal RejectedQuantity { get; set; }
        public decimal AcceptedQuantity => ReceivedQuantity - RejectedQuantity;
        public decimal ActualPurchaseCost { get; set; }
        public decimal ActualUnitCost { get; set; }
        public decimal LineTotal { get; set; }
        public string? SupplierBatchNumber { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public string? RejectionReason { get; set; }
        public string? PriceChangeReason { get; set; }
    }

    public class ReceiptOrderLine
    {
        public PurchaseOrderItem OrderItem { get; set; } = new();
        public decimal PreviouslyAccepted { get; set; }
        public bool TracksExpiry { get; set; }
        public decimal Remaining => OrderItem.OrderedBaseQuantity - PreviouslyAccepted;
        public string Label => $"{OrderItem.ProductNameSnapshot} | Remaining {Remaining:0.###} {OrderItem.BaseUnitSnapshot} | Rs. {OrderItem.OrderPurchaseCost:N2} / {OrderItem.PurchaseUnitSnapshot}";
    }
}
