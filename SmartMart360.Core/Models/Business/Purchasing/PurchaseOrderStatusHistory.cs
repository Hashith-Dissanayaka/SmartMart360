using System;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class PurchaseOrderStatusHistory
    {
        public long StatusHistoryId { get; set; }
        public int PurchaseOrderId { get; set; }
        public string EventType { get; set; } = "";
        public PurchaseOrderStatus? PreviousStatus { get; set; }
        public PurchaseOrderStatus NewStatus { get; set; }
        public int? ChangedBy { get; set; }
        public string? ChangedByNameSnapshot { get; set; }
        public string? ChangedByRoleSnapshot { get; set; }
        public DateTime ChangedAt { get; set; }
        public string? Reason { get; set; }
    }
}
