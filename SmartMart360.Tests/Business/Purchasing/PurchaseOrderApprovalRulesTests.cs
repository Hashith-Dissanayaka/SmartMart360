using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class PurchaseOrderApprovalRulesTests
    {
        [Theory]
        [InlineData("Manager", true)]
        [InlineData("Stock Keeper", true)]
        [InlineData("Cashier", false)]
        [InlineData("Admin", false)]
        public void CreatePermission(string role, bool expected)
        { Assert.Equal(expected, PurchaseOrderApprovalRules.CanCreate(role)); }

        [Theory]
        [InlineData("Manager", 2, PurchaseOrderStatus.Draft, true)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Returned, true)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Draft, true)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Returned, true)]
        [InlineData("Stock Keeper", 2, PurchaseOrderStatus.Draft, false)]
        [InlineData("Stock Keeper", 2, PurchaseOrderStatus.Returned, false)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Ordered, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Rejected, false)]
        [InlineData("Cashier", 1, PurchaseOrderStatus.Draft, false)]
        [InlineData("Admin", 1, PurchaseOrderStatus.Draft, false)]
        [InlineData("Stock Keeper", 0, PurchaseOrderStatus.Draft, false)]
        public void EditPermissionAndStockKeeperSubmission(string role, int userId, PurchaseOrderStatus status, bool expected)
        {
            PurchaseOrder order = new PurchaseOrder { CreatedBy = 1, Status = status };
            Assert.Equal(expected, PurchaseOrderApprovalRules.CanEdit(role, userId, order));
            Assert.Equal(role == "Stock Keeper" && expected, PurchaseOrderApprovalRules.CanSubmit(role, userId, order));
        }
        [Theory]
        [InlineData(1, PurchaseOrderStatus.Draft)]
        [InlineData(1, PurchaseOrderStatus.Returned)]
        [InlineData(2, PurchaseOrderStatus.Draft)]
        [InlineData(2, PurchaseOrderStatus.Returned)]
        public void ManagerCannotSubmitAnyDraft(int userId, PurchaseOrderStatus status)
        {
            PurchaseOrder order = new PurchaseOrder { CreatedBy = 1, Status = status };
            Assert.False(PurchaseOrderApprovalRules.CanSubmit("Manager", userId, order));
        }
        [Theory]
        [InlineData("Manager", 1, PurchaseOrderStatus.Draft, true)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Draft, false)]
        [InlineData("Manager", 2, PurchaseOrderStatus.PendingApproval, true)]
        [InlineData("Manager", 1, PurchaseOrderStatus.PendingApproval, true)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Draft, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Returned, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Rejected, false)]
        [InlineData("Admin", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Manager", 0, PurchaseOrderStatus.PendingApproval, false)]
        public void ApprovePermission(string role, int userId, PurchaseOrderStatus status, bool expected)
        { Assert.Equal(expected, PurchaseOrderApprovalRules.CanApprove(role, userId, new PurchaseOrder { CreatedBy = 1, Status = status })); }
        [Theory]
        [InlineData("Manager", 2, PurchaseOrderStatus.PendingApproval, true)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Draft, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Returned, false)]
        [InlineData("Manager", 1, PurchaseOrderStatus.Rejected, false)]
        [InlineData("Cashier", 1, PurchaseOrderStatus.PendingApproval, false)]
        public void ReviewPermission(string role, int userId, PurchaseOrderStatus status, bool expected)
        { Assert.Equal(expected, PurchaseOrderApprovalRules.CanReview(role, userId, new PurchaseOrder { CreatedBy = 1, Status = status })); }
        [Theory]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Draft, true)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Returned, true)]
        [InlineData("Stock Keeper", 2, PurchaseOrderStatus.Draft, false)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.PendingApproval, false)]
        [InlineData("Stock Keeper", 1, PurchaseOrderStatus.Ordered, false)]
        [InlineData("Manager", 2, PurchaseOrderStatus.PendingApproval, true)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Ordered, true)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Returned, true)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Received, false)]
        [InlineData("Manager", 2, PurchaseOrderStatus.PartiallyReceived, false)]
        [InlineData("Manager", 2, PurchaseOrderStatus.Rejected, false)]
        [InlineData("Admin", 1, PurchaseOrderStatus.Draft, false)]
        public void CancelPermission(string role, int userId, PurchaseOrderStatus status, bool expected)
        { Assert.Equal(expected, PurchaseOrderApprovalRules.CanCancel(role, userId, new PurchaseOrder { CreatedBy = 1, Status = status })); }
        [Theory]
        [InlineData(PurchaseOrderStatus.PendingApproval, "Pending Approval")]
        [InlineData(PurchaseOrderStatus.Returned, "Returned")]
        [InlineData(PurchaseOrderStatus.Rejected, "Rejected")]
        public void NewStatusRoundTrips(PurchaseOrderStatus status, string text)
        {
            Assert.Equal(text, PurchaseOrderStatusText.ToDatabaseValue(status));
            Assert.Equal(status, PurchaseOrderStatusText.FromDatabaseValue(text));
        }
        [Theory]
        [InlineData(PurchaseOrderStatus.Draft, PurchaseOrderStatus.PendingApproval, false, null, true)]
        [InlineData(PurchaseOrderStatus.Returned, PurchaseOrderStatus.PendingApproval, false, null, true)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Ordered, false, null, true)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Returned, false, "Check price", true)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Rejected, false, "Not needed", true)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Returned, false, " ", false)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Rejected, false, null, false)]
        [InlineData(PurchaseOrderStatus.Draft, PurchaseOrderStatus.Rejected, false, "No", false)]
        [InlineData(PurchaseOrderStatus.Returned, PurchaseOrderStatus.Ordered, false, null, false)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Cancelled, false, "No", true)]
        [InlineData(PurchaseOrderStatus.Returned, PurchaseOrderStatus.Cancelled, false, "No", true)]
        [InlineData(PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Ordered, true, null, false)]
        [InlineData(PurchaseOrderStatus.Rejected, PurchaseOrderStatus.PendingApproval, false, null, false)]
        public void ApprovalTransitions(PurchaseOrderStatus from, PurchaseOrderStatus to, bool accepted, string? reason, bool expected)
        { Assert.Equal(expected, PurchaseOrderValidationService.ValidateManualTransition(from, to, accepted, reason) == ""); }

        [Theory]
        [InlineData(PurchaseOrderStatus.Draft)]
        [InlineData(PurchaseOrderStatus.Returned)]
        [InlineData(PurchaseOrderStatus.PendingApproval)]
        public void EmptyOrderCannotBeSubmittedOrApproved(PurchaseOrderStatus status)
        {
            PurchaseOrder order = new PurchaseOrder { Status = status, CreatedBy = 1, SupplierId = 1, SupplierNameSnapshot = "Supplier" };
            Assert.NotEqual("", PurchaseOrderValidationService.ValidateForConfirmation(order));
        }
    }
}
