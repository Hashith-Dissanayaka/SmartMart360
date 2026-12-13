using System;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public enum PurchaseOrderStatus
    {
        Draft, Ordered, PartiallyReceived, Received, Cancelled, Closed, PendingApproval, Returned, Rejected
    }

    // Explicit mapping: MySQL uses a space in "Partially Received".
    public static class PurchaseOrderStatusText
    {
        public static string ToDatabaseValue(PurchaseOrderStatus status)
        {
            if (status == PurchaseOrderStatus.Draft) return "Draft";
            if (status == PurchaseOrderStatus.Ordered) return "Ordered";
            if (status == PurchaseOrderStatus.PartiallyReceived) return "Partially Received";
            if (status == PurchaseOrderStatus.Received) return "Received";
            if (status == PurchaseOrderStatus.Cancelled) return "Cancelled";
            if (status == PurchaseOrderStatus.Closed) return "Closed";
            if (status == PurchaseOrderStatus.PendingApproval) return "Pending Approval";
            if (status == PurchaseOrderStatus.Returned) return "Returned";
            if (status == PurchaseOrderStatus.Rejected) return "Rejected";
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        public static PurchaseOrderStatus FromDatabaseValue(string value)
        {
            if (value == "Draft") return PurchaseOrderStatus.Draft;
            if (value == "Ordered") return PurchaseOrderStatus.Ordered;
            if (value == "Partially Received") return PurchaseOrderStatus.PartiallyReceived;
            if (value == "Received") return PurchaseOrderStatus.Received;
            if (value == "Cancelled") return PurchaseOrderStatus.Cancelled;
            if (value == "Closed") return PurchaseOrderStatus.Closed;
            if (value == "Pending Approval") return PurchaseOrderStatus.PendingApproval;
            if (value == "Returned") return PurchaseOrderStatus.Returned;
            if (value == "Rejected") return PurchaseOrderStatus.Rejected;
            throw new ArgumentException("Unknown purchase order status.", nameof(value));
        }
    }
}
