using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    // Pure rules: service passes the authenticated role and the locked database order.
    public static class PurchaseOrderApprovalRules
    {
        public static bool CanCreate(string role)
        {
            return role == "Manager" || role == "Stock Keeper";
        }

        public static bool IsEditableStatus(PurchaseOrderStatus status)
        {
            return status == PurchaseOrderStatus.Draft || status == PurchaseOrderStatus.Returned;
        }

        public static bool CanEdit(string role, int userId, PurchaseOrder order)
        {
            if (userId <= 0 || order == null || !IsEditableStatus(order.Status)) return false;
            return role == "Manager" || (role == "Stock Keeper" && order.CreatedBy == userId);
        }

        public static bool CanSubmit(string role, int userId, PurchaseOrder order)
        {
            return role == "Stock Keeper" && CanEdit(role, userId, order);
        }

        public static bool CanApprove(string role, int userId, PurchaseOrder order)
        {
            if (role != "Manager" || userId <= 0 || order == null) return false;
            return order.Status == PurchaseOrderStatus.PendingApproval ||
                (order.Status == PurchaseOrderStatus.Draft && order.CreatedBy == userId);
        }

        public static bool CanReview(string role, int userId, PurchaseOrder order)
        {
            return role == "Manager" && userId > 0 && order != null && order.Status == PurchaseOrderStatus.PendingApproval;
        }

        public static bool CanCancel(string role, int userId, PurchaseOrder order)
        {
            if (userId <= 0 || order == null) return false;
            if (role == "Manager") return IsEditableStatus(order.Status) ||
                order.Status == PurchaseOrderStatus.PendingApproval || order.Status == PurchaseOrderStatus.Ordered;
            return role == "Stock Keeper" && CanEdit(role, userId, order);
        }
    }
}
