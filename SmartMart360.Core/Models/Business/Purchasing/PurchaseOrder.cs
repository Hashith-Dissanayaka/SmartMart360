using System;
using System.Collections.Generic;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class PurchaseOrder
    {
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = "";
        public int SupplierId { get; set; }
        public string SupplierNameSnapshot { get; set; } = "";
        public DateTime OrderDate { get; set; } = DateTime.Today;
        public DateTime? ExpectedDeliveryDate { get; set; }
        public int CreditDays { get; set; }
        public int? DefaultCreditDaysSnapshot { get; set; }
        public string? CreditTermsChangeReason { get; set; }
        public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
        public decimal OrderTotal { get; set; }
        public string? Notes { get; set; }
        public int CreatedBy { get; set; }
        public int? ConfirmedBy { get; set; }
        public DateTime? ConfirmedAt { get; set; }
        public int? CancelledBy { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancellationReason { get; set; }
        public int? ClosedBy { get; set; }
        public DateTime? ClosedAt { get; set; }
        public string? ClosureReason { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        // Latest audit event ID: detects status round trips even within one second.
        public long LatestStatusHistoryId { get; set; }
        public List<PurchaseOrderItem> Items { get; } = new List<PurchaseOrderItem>();
    }
}
