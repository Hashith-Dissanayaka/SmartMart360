using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories.Business.Purchasing;

namespace SmartMart360.Data.Services.Business.Purchasing
{
    public class PurchaseOrderService
    {
        private readonly PurchaseOrderRepository repository = new PurchaseOrderRepository();
        private readonly SupplierRepository supplierRepository = new SupplierRepository();

        // UI helper only; every operation verifies the actual account in MySQL.
        public bool CanManagePurchaseOrders(User currentUser)
        {
            return currentUser != null && currentUser.UserId > 0 && currentUser.IsActive
                && currentUser.Role == "Manager";
        }

        private void CheckAccess(User currentUser, bool write, MySqlConnection con, MySqlTransaction transaction)
        {
            if (currentUser == null || !currentUser.IsActive || currentUser.UserId <= 0)
                throw new InvalidOperationException("Sign in with an active account.");
            string query = "SELECT role, is_active FROM users WHERE user_id = @id";
            if (write) query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", currentUser.UserId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean("is_active") || reader.GetString("role") != currentUser.Role)
                throw new InvalidOperationException("Your account has changed. Sign in again.");
            string role = reader.GetString("role");
            if (role != "Manager" && role != "Stock Keeper")
                throw new InvalidOperationException("You do not have access to purchase orders.");
            // Role-specific write authorization is checked for each operation after locking the order.
        }

        private PurchaseOrder RequireOrder(int id, bool lockRows, MySqlConnection con, MySqlTransaction transaction)
        {
            if (id <= 0) throw new InvalidOperationException("Select a valid purchase order.");
            PurchaseOrder? order = repository.GetOrder(id, lockRows, con, transaction);
            if (order == null) throw new InvalidOperationException("Purchase order not found. Refresh the list.");
            return order;
        }

        private Supplier RequireActiveSupplier(int id, MySqlConnection con, MySqlTransaction transaction)
        {
            if (id <= 0) throw new InvalidOperationException("Select a supplier.");
            Supplier? supplier = supplierRepository.GetSupplier(id, true, con, transaction);
            if (supplier == null || !supplier.IsActive)
                throw new InvalidOperationException("The selected supplier is no longer active. Select another supplier.");
            return supplier;
        }

        private PurchaseOrderItem RequireConfiguration(PurchaseOrderItem item,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (item == null || item.ProductId <= 0 || item.PurchaseUnitId <= 0)
                throw new InvalidOperationException("Select a product and purchase configuration.");
            PurchaseOrderItem? source = repository.GetActiveConfiguration(item.ProductId, item.PurchaseUnitId, con, transaction);
            if (source == null)
                throw new InvalidOperationException("A product, purchase configuration or unit is inactive or invalid. Refresh the order items.");
            return source;
        }

        private string CleanSearch(string? search)
        {
            if (string.IsNullOrWhiteSpace(search)) return "";
            return search.Trim();
        }

        // Header-only list for the management page. GetPurchaseOrder loads the full order.
        public List<PurchaseOrder> GetPurchaseOrders(User currentUser, string? search = null,
            PurchaseOrderStatus? status = null, int? supplierId = null)
        {
            if (supplierId.HasValue && supplierId.Value <= 0)
                throw new InvalidOperationException("Invalid supplier filter.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<PurchaseOrder> orders = repository.GetOrders(CleanSearch(search), status, supplierId, con, transaction);
            transaction.Commit();
            return orders;
        }

        public PurchaseOrder GetPurchaseOrder(User currentUser, int purchaseOrderId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            // One consistent snapshot for header and item reads.
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.RepeatableRead);
            CheckAccess(currentUser, false, con, transaction);
            PurchaseOrder order = RequireOrder(purchaseOrderId, false, con, transaction);
            transaction.Commit();
            return order;
        }

        public List<Supplier> GetActiveSuppliers(User currentUser)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<Supplier> suppliers = supplierRepository.GetSuppliers(true, con, transaction);
            transaction.Commit();
            return suppliers;
        }

        // Each returned item is a lookup template. Set OrderedQuantity and OrderPurchaseCost
        // on a separate object before adding it to the draft. Reference cost may be zero.
        public List<PurchaseOrderItem> GetAvailableConfigurations(User currentUser,
            string? search = null, int? productId = null)
        {
            if (productId.HasValue && productId.Value <= 0)
                throw new InvalidOperationException("Invalid product filter.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<PurchaseOrderItem> items = repository.GetAvailableConfigurations(CleanSearch(search), productId, con, transaction);
            transaction.Commit();
            return items;
        }

        private bool SameConfigurationSnapshot(PurchaseOrderItem a, PurchaseOrderItem b)
        {
            return a.ProductId == b.ProductId && a.PurchaseUnitId == b.PurchaseUnitId
                && a.ProductNameSnapshot == b.ProductNameSnapshot && a.BarcodeSnapshot == b.BarcodeSnapshot
                && a.PurchaseUnitSnapshot == b.PurchaseUnitSnapshot && a.BaseUnitSnapshot == b.BaseUnitSnapshot
                && a.PurchaseAllowsDecimal == b.PurchaseAllowsDecimal && a.BaseAllowsDecimal == b.BaseAllowsDecimal
                && a.ConversionFactor == b.ConversionFactor && a.ReferencePurchaseCost == b.ReferencePurchaseCost;
        }

        // Keep the original full details object unchanged while editing a separate copy.
        // Comparing content as well as updated_at prevents lost updates within one second.
        private void EnsureUnchanged(PurchaseOrder original, PurchaseOrder current)
        {
            if (original.PurchaseOrderId != current.PurchaseOrderId || original.PoNumber != current.PoNumber
                || original.UpdatedAt != current.UpdatedAt || original.Status != current.Status
                || original.LatestStatusHistoryId != current.LatestStatusHistoryId
                || original.SupplierId != current.SupplierId || original.SupplierNameSnapshot != current.SupplierNameSnapshot
                || original.OrderDate != current.OrderDate || original.ExpectedDeliveryDate != current.ExpectedDeliveryDate
                || original.CreditDays != current.CreditDays || original.DefaultCreditDaysSnapshot != current.DefaultCreditDaysSnapshot
                || original.CreditTermsChangeReason != current.CreditTermsChangeReason || original.Notes != current.Notes
                || original.OrderTotal != current.OrderTotal || original.CreatedBy != current.CreatedBy
                || original.ConfirmedBy != current.ConfirmedBy || original.ConfirmedAt != current.ConfirmedAt
                || original.CancelledBy != current.CancelledBy || original.CancelledAt != current.CancelledAt
                || original.CancellationReason != current.CancellationReason || original.ClosedBy != current.ClosedBy
                || original.ClosedAt != current.ClosedAt || original.ClosureReason != current.ClosureReason
                || original.Items.Count != current.Items.Count)
                throw new InvalidOperationException("This purchase order has changed. Reload its details and try again.");

            // Details are loaded in item-ID order by the repository.
            for (int i = 0; i < current.Items.Count; i++)
            {
                PurchaseOrderItem a = original.Items[i];
                PurchaseOrderItem b = current.Items[i];
                if (a == null || a.PurchaseOrderItemId != b.PurchaseOrderItemId
                    || a.PurchaseOrderId != b.PurchaseOrderId || !SameConfigurationSnapshot(a, b)
                    || a.OrderedQuantity != b.OrderedQuantity || a.OrderedBaseQuantity != b.OrderedBaseQuantity
                    || a.OrderPurchaseCost != b.OrderPurchaseCost || a.PriceChangeReason != b.PriceChangeReason || a.LineTotal != b.LineTotal)
                    throw new InvalidOperationException("Order items have changed. Reload the purchase order and try again.");
            }
        }

        private DateTime GetDatabaseDateTime(MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand("SELECT CURRENT_TIMESTAMP", con, transaction);
            return Convert.ToDateTime(cmd.ExecuteScalar());
        }

        // Build a separate trusted draft. Do not mutate the caller's object on failure.
        private PurchaseOrder PrepareDraft(User currentUser, PurchaseOrder input, PurchaseOrder? existing,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (!PurchaseOrderApprovalRules.IsEditableStatus(input.Status) || (existing == null && input.Status != PurchaseOrderStatus.Draft))
                throw new InvalidOperationException("Only draft orders can be saved.");
            if (existing != null && existing.SupplierId != input.SupplierId && existing.Items.Count > 0 && input.Items.Count > 0)
                throw new InvalidOperationException("Save an empty draft before changing supplier and adding new items.");
            Supplier supplier = RequireActiveSupplier(input.SupplierId, con, transaction);
            PurchaseOrder draft = new PurchaseOrder();
            if (existing == null)
            {
                draft.CreatedBy = currentUser.UserId;
                draft.OrderDate = GetDatabaseDateTime(con, transaction);
            }
            else
            {
                draft.PurchaseOrderId = existing.PurchaseOrderId;
                draft.PoNumber = existing.PoNumber;
                draft.CreatedBy = existing.CreatedBy;
                draft.Status = existing.Status;
                draft.OrderDate = existing.OrderDate;
            }
            draft.SupplierId = supplier.SupplierId;
            draft.SupplierNameSnapshot = supplier.SupplierName;
            draft.ExpectedDeliveryDate = input.ExpectedDeliveryDate;
            draft.CreditDays = input.CreditDays;
            if (input.DefaultCreditDaysSnapshot != supplier.DefaultCreditDays)
                throw new InvalidOperationException("Supplier default credit terms changed. Reload the order before saving.");
            draft.DefaultCreditDaysSnapshot = supplier.DefaultCreditDays;
            draft.CreditTermsChangeReason = string.IsNullOrWhiteSpace(input.CreditTermsChangeReason) ? null : input.CreditTermsChangeReason.Trim();
            draft.Notes = input.Notes;

            foreach (PurchaseOrderItem item in input.Items)
            {
                PurchaseOrderItem source = RequireConfiguration(item, con, transaction);
                // If a template changed since it was displayed, ask the user to reselect it.
                // Never silently change the package size or quantity rules under a quoted price.
                if (!SameConfigurationSnapshot(item, source))
                    throw new InvalidOperationException("Product details or reference cost have changed. Reselect the purchase configuration and review the order price.");
                source.OrderedQuantity = item.OrderedQuantity;
                source.OrderPurchaseCost = item.OrderPurchaseCost;
                source.PriceChangeReason = string.IsNullOrWhiteSpace(item.PriceChangeReason) ? null : item.PriceChangeReason.Trim();
                draft.Items.Add(source);
            }
            PurchaseOrderValidationService.NormalizeDraft(draft);
            string error = PurchaseOrderValidationService.ValidateDraft(draft);
            if (error != "") throw new InvalidOperationException(error);
            string varianceError = PurchaseOrderVarianceRules.Validate(draft);
            if (varianceError != "") throw new InvalidOperationException(varianceError);
            PurchaseOrderCalculationService.RecalculateOrder(draft);
            return draft;
        }

        // A new draft uses ID 0. Return the persisted object, including the final PO number.
        public PurchaseOrder AddDraft(User currentUser, PurchaseOrder draft)
        {
            return AddNewOrder(currentUser, draft, false, false);
        }

        // A new Manager order is reviewed before saving and committed as Ordered in one transaction.
        public PurchaseOrder AddConfirmedOrder(User currentUser, PurchaseOrder reviewed, bool acceptVariances = false)
        {
            return AddNewOrder(currentUser, reviewed, true, acceptVariances);
        }

        private PurchaseOrder AddNewOrder(User currentUser, PurchaseOrder draft, bool confirm, bool acceptVariances)
        {
            if (draft == null || draft.PurchaseOrderId != 0)
                throw new InvalidOperationException("A new purchase order must have no ID.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            if (confirm && !CanManagePurchaseOrders(currentUser))
                throw new InvalidOperationException("Only a Manager can directly confirm a new order.");
            PurchaseOrder prepared = PrepareDraft(currentUser, draft, null, con, transaction);
            if (confirm)
            {
                // Preparation verifies the current supplier terms and product snapshots.
                // Reject changes to the supplier name or the reviewed monetary total as well.
                if (prepared.SupplierNameSnapshot != draft.SupplierNameSnapshot || prepared.OrderTotal != draft.OrderTotal)
                    throw new InvalidOperationException("The reviewed order details have changed. Review the order again.");
                string error = PurchaseOrderValidationService.ValidateForConfirmation(prepared);
                if (error != "") throw new InvalidOperationException(error);
                error = PurchaseOrderVarianceRules.ValidateApproval(prepared, acceptVariances);
                if (error != "") throw new InvalidOperationException(error);
            }
            prepared.PurchaseOrderId = repository.InsertDraft(prepared, con, transaction);
            repository.ReplaceDraftItems(prepared, con, transaction);
            repository.AddHistory(prepared.PurchaseOrderId, "Created", null, PurchaseOrderStatus.Draft, currentUser.UserId, null, con, transaction);
            if (confirm)
            {
                PurchaseOrder current = RequireOrder(prepared.PurchaseOrderId, true, con, transaction);
                ConfirmWithinTransaction(currentUser, current, acceptVariances, con, transaction);
            }
            PurchaseOrder saved = RequireOrder(prepared.PurchaseOrderId, false, con, transaction);
            transaction.Commit();
            return saved;
        }

        public PurchaseOrder UpdateDraft(User currentUser, PurchaseOrder draft, PurchaseOrder original)
        {
            if (draft == null || original == null || ReferenceEquals(draft, original)
                || draft.PurchaseOrderId <= 0 || draft.PurchaseOrderId != original.PurchaseOrderId)
                throw new InvalidOperationException("Load the original order and edit a separate copy.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            PurchaseOrder current = RequireOrder(draft.PurchaseOrderId, true, con, transaction);
            EnsureUnchanged(original, current);
            if (!PurchaseOrderApprovalRules.CanEdit(currentUser.Role, currentUser.UserId, current))
                throw new InvalidOperationException("You cannot edit this order. Only eligible draft/returned orders may be edited.");
            PurchaseOrder prepared = PrepareDraft(currentUser, draft, current, con, transaction);
            repository.UpdateDraft(prepared, con, transaction);
            repository.ReplaceDraftItems(prepared, con, transaction);
            PurchaseOrder saved = RequireOrder(prepared.PurchaseOrderId, false, con, transaction);
            transaction.Commit();
            return saved;
        }

        // Confirm exactly the saved and reviewed draft. Do not silently change its snapshots.
        public PurchaseOrder ConfirmOrder(User currentUser, PurchaseOrder original, bool acceptVariances = false)
        {
            if (original == null) throw new InvalidOperationException("Open the purchase order details first.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            PurchaseOrder current = RequireOrder(original.PurchaseOrderId, true, con, transaction);
            EnsureUnchanged(original, current);
            ConfirmWithinTransaction(currentUser, current, acceptVariances, con, transaction);
            PurchaseOrder saved = RequireOrder(current.PurchaseOrderId, false, con, transaction);
            transaction.Commit();
            return saved;
        }

        private void ConfirmWithinTransaction(User currentUser, PurchaseOrder current, bool acceptVariances,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (!PurchaseOrderApprovalRules.CanApprove(currentUser.Role, currentUser.UserId, current))
                throw new InvalidOperationException("Only a Manager can approve a submitted order or confirm their own draft.");
            string error = PurchaseOrderValidationService.ValidateManualTransition(current.Status, PurchaseOrderStatus.Ordered, false);
            if (error != "") throw new InvalidOperationException(error);
            ValidateReadyOrder(current, con, transaction);
            string varianceError = PurchaseOrderVarianceRules.ValidateApproval(current, acceptVariances);
            if (varianceError != "") throw new InvalidOperationException(varianceError);
            repository.ConfirmOrder(current.PurchaseOrderId, currentUser.UserId, con, transaction);
            string? reason = current.Status == PurchaseOrderStatus.Draft
                ? "Manager directly confirmed own order (no independent approval)." : null;
            if (PurchaseOrderVarianceRules.NeedsReview(current))
                reason = (reason == null ? "" : reason + " ") + "Manager explicitly accepted price and/or credit terms variances.";
            repository.AddHistory(current.PurchaseOrderId, "Approved", current.Status, PurchaseOrderStatus.Ordered, currentUser.UserId,
                reason, con, transaction);
        }

        public PurchaseOrder CancelOrder(User currentUser, PurchaseOrder original, string? reason)
        {
            if (original == null) throw new InvalidOperationException("Open the purchase order details first.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            PurchaseOrder current = RequireOrder(original.PurchaseOrderId, true, con, transaction);
            EnsureUnchanged(original, current);
            if (!PurchaseOrderApprovalRules.CanCancel(currentUser.Role, currentUser.UserId, current))
                throw new InvalidOperationException("You cannot cancel this order.");
            // GRN confirmation locks the same parent row. Check actual accepted stock,
            // not a UI quantity or only the displayed PO status.
            bool hasAcceptedGoods;
            using (MySqlCommand cmd = new MySqlCommand(@"SELECT EXISTS(SELECT 1 FROM grn_items i
                INNER JOIN goods_received_notes g ON g.grn_id = i.grn_id
                WHERE g.purchase_order_id = @id AND g.status = 'Completed' AND i.accepted_base_quantity > 0)", con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", current.PurchaseOrderId);
                hasAcceptedGoods = Convert.ToBoolean(cmd.ExecuteScalar());
            }
            using (MySqlCommand cmd = new MySqlCommand(@"SELECT EXISTS(SELECT 1 FROM goods_received_notes
                WHERE purchase_order_id = @id AND status = 'Draft')", con, transaction))
            {
                cmd.Parameters.AddWithValue("@id", current.PurchaseOrderId);
                if (Convert.ToBoolean(cmd.ExecuteScalar()))
                    throw new InvalidOperationException("Cancel or complete draft GRNs before cancelling this purchase order.");
            }
            string error = PurchaseOrderValidationService.ValidateManualTransition(current.Status, PurchaseOrderStatus.Cancelled, hasAcceptedGoods, reason);
            if (error != "") throw new InvalidOperationException(error);
            repository.CancelOrder(current.PurchaseOrderId, currentUser.UserId, reason!.Trim(), con, transaction);
            repository.AddHistory(current.PurchaseOrderId, "Cancelled", current.Status, PurchaseOrderStatus.Cancelled, currentUser.UserId, reason.Trim(), con, transaction);
            PurchaseOrder saved = RequireOrder(current.PurchaseOrderId, false, con, transaction);
            transaction.Commit();
            return saved;
        }
        // Uncommitted transactions are rolled back on disposal when an operation fails.

        // Keep the old manager-only UI helper unchanged until Phase 06.3 updates the UI.
        public bool CanCreatePurchaseOrders(User currentUser)
        {
            return currentUser != null && currentUser.IsActive && currentUser.UserId > 0 && PurchaseOrderApprovalRules.CanCreate(currentUser.Role);
        }

        private void ValidateReadyOrder(PurchaseOrder current, MySqlConnection con, MySqlTransaction transaction)
        {
            string error = PurchaseOrderValidationService.ValidateForConfirmation(current);
            if (error != "") throw new InvalidOperationException(error);
            Supplier supplier = RequireActiveSupplier(current.SupplierId, con, transaction);
            string varianceError = PurchaseOrderVarianceRules.Validate(current);
            if (varianceError != "") throw new InvalidOperationException(varianceError);
            if (current.DefaultCreditDaysSnapshot != supplier.DefaultCreditDays)
                throw new InvalidOperationException("Supplier default credit terms changed. Edit or return the order for correction.");
            if (supplier.SupplierName != current.SupplierNameSnapshot)
                throw new InvalidOperationException("Supplier details have changed. Return the order for corrections or edit and save it before submitting or approving.");
            foreach (PurchaseOrderItem item in current.Items)
            {
                PurchaseOrderItem source = RequireConfiguration(item, con, transaction);
                if (!SameConfigurationSnapshot(item, source))
                    throw new InvalidOperationException("Product details or reference cost have changed. Return or edit the order and reselect the affected configuration.");
                if (item.OrderedBaseQuantity != PurchaseOrderCalculationService.CalculateBaseQuantity(item.OrderedQuantity, item.ConversionFactor)
                    || item.LineTotal != PurchaseOrderCalculationService.CalculateLineTotal(item.OrderedQuantity, item.OrderPurchaseCost))
                    throw new InvalidOperationException("Saved order item calculations are inconsistent. Edit and save the draft again.");
            }
            if (current.OrderTotal != PurchaseOrderCalculationService.CalculateOrderTotal(current.Items))
                throw new InvalidOperationException("Saved order total is inconsistent. Edit and save the draft again.");
        }

        public PurchaseOrder SubmitOrder(User currentUser, PurchaseOrder original)
        {
            return ChangeApproval(currentUser, original, PurchaseOrderStatus.PendingApproval, null);
        }

        public PurchaseOrder ApproveOrder(User currentUser, PurchaseOrder original, bool acceptVariances = false)
        {
            // ConfirmOrder enforces manager-only permission and writes the approval event.
            return ConfirmOrder(currentUser, original, acceptVariances);
        }

        public PurchaseOrder ReturnOrder(User currentUser, PurchaseOrder original, string? reason)
        {
            return ChangeApproval(currentUser, original, PurchaseOrderStatus.Returned, reason);
        }

        public PurchaseOrder RejectOrder(User currentUser, PurchaseOrder original, string? reason)
        {
            return ChangeApproval(currentUser, original, PurchaseOrderStatus.Rejected, reason);
        }

        private PurchaseOrder ChangeApproval(User currentUser, PurchaseOrder original, PurchaseOrderStatus target, string? reason)
        {
            if (original == null) throw new InvalidOperationException("Open the purchase order details first.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            PurchaseOrder current = RequireOrder(original.PurchaseOrderId, true, con, transaction);
            EnsureUnchanged(original, current);
            string eventType;
            if (target == PurchaseOrderStatus.PendingApproval)
            {
                if (!PurchaseOrderApprovalRules.CanSubmit(currentUser.Role, currentUser.UserId, current))
                    throw new InvalidOperationException("You cannot submit this order.");
                ValidateReadyOrder(current, con, transaction);
                eventType = "Submitted";
                reason = null;
            }
            else if (target == PurchaseOrderStatus.Returned || target == PurchaseOrderStatus.Rejected)
            {
                if (!PurchaseOrderApprovalRules.CanReview(currentUser.Role, currentUser.UserId, current))
                    throw new InvalidOperationException("Only a Manager can review a pending order.");
                string reasonError = PurchaseOrderValidationService.ValidateReason(reason);
                if (reasonError != "") throw new InvalidOperationException(reasonError);
                reason = reason!.Trim();
                eventType = PurchaseOrderStatusText.ToDatabaseValue(target);
            }
            else throw new InvalidOperationException("Invalid approval action.");
            string error = PurchaseOrderValidationService.ValidateManualTransition(current.Status, target, false, reason);
            if (error != "") throw new InvalidOperationException(error);
            repository.ChangeApprovalStatus(current.PurchaseOrderId, current.Status, target, con, transaction);
            repository.AddHistory(current.PurchaseOrderId, eventType, current.Status, target, currentUser.UserId, reason, con, transaction);
            PurchaseOrder saved = RequireOrder(current.PurchaseOrderId, false, con, transaction);
            transaction.Commit();
            return saved;
        }

        public List<PurchaseOrderStatusHistory> GetOrderHistory(User currentUser, int purchaseOrderId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.RepeatableRead);
            CheckAccess(currentUser, false, con, transaction);
            RequireOrder(purchaseOrderId, false, con, transaction);
            List<PurchaseOrderStatusHistory> history = repository.GetHistory(purchaseOrderId, con, transaction);
            transaction.Commit();
            return history;
        }
    }
}
