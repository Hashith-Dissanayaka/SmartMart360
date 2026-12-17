using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Purchasing
{
    public partial class PurchaseOrderManagementPage : UserControl
    {
        private readonly User currentUser;
        private readonly PurchaseOrderService service = new PurchaseOrderService();
        private List<PurchaseOrder> orders = new List<PurchaseOrder>();
        private bool ready, busy, loaded;
        private class FilterOption
        {
            public string Label { get; set; } = "";
            public int? SupplierId { get; set; }
            public PurchaseOrderStatus? Status { get; set; }
        }
        public PurchaseOrderManagementPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            List<FilterOption> options = new List<FilterOption>();
            options.Add(new FilterOption { Label = "All statuses" });
            foreach (PurchaseOrderStatus status in Enum.GetValues<PurchaseOrderStatus>())
                options.Add(new FilterOption { Label = PurchaseOrderStatusText.ToDatabaseValue(status), Status = status });
            StatusFilter.ItemsSource = options;
            StatusFilter.SelectedIndex = 0;
            ready = true;
            UpdateButtons();
        }
        private bool CanCreate { get { return service.CanCreatePurchaseOrders(currentUser); } }
        private bool CanManage { get { return service.CanManagePurchaseOrders(currentUser); } }
        private bool CanPerform(PurchaseOrder order, string action)
        {
            if (!CanCreate) return false;
            if (action == "Edit") return PurchaseOrderApprovalRules.CanEdit(currentUser.Role, currentUser.UserId, order);
            if (action == "Submit") return PurchaseOrderApprovalRules.CanSubmit(currentUser.Role, currentUser.UserId, order);
            if (action == "Confirm") return order.Status == PurchaseOrderStatus.Draft && PurchaseOrderApprovalRules.CanApprove(currentUser.Role, currentUser.UserId, order);
            if (action == "Approve") return order.Status == PurchaseOrderStatus.PendingApproval && PurchaseOrderApprovalRules.CanApprove(currentUser.Role, currentUser.UserId, order);
            if (action == "Return" || action == "Reject") return PurchaseOrderApprovalRules.CanReview(currentUser.Role, currentUser.UserId, order);
            if (action == "Cancel") return PurchaseOrderApprovalRules.CanCancel(currentUser.Role, currentUser.UserId, order);
            return false;
        }
        private void UpdateRowAction(Button button)
        {
            string action = button.Tag as string ?? "";
            PurchaseOrder? order = button.DataContext as PurchaseOrder;
            bool pendingReview = CanManage && order != null && order.Status == PurchaseOrderStatus.PendingApproval;
            bool reviewAction = action == "Approve" || action == "Return" || action == "Reject";
            bool visible = CanCreate;
            if (reviewAction) visible = pendingReview;
            else if (action == "Confirm") visible = CanManage && !pendingReview;
            else if (action == "Submit") visible = currentUser.Role == "Stock Keeper" && CanCreate && !pendingReview;
            else if (action == "Edit") visible = CanCreate && !pendingReview;
            button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            button.IsEnabled = visible && order != null && CanPerform(order, action);
        }
        private void ActionButton_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is Button button) UpdateRowAction(button);
        }
        private void ActionButton_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Button button) UpdateRowAction(button);
        }
        private void UpdateButtons()
        {
            if (!ready) return;
            AddButton.Visibility = CanCreate ? Visibility.Visible : Visibility.Collapsed;
            RefreshButton.IsEnabled = !busy;
            AddButton.IsEnabled = loaded && !busy && CanCreate;
            OrderTable.IsEnabled = SearchBox.IsEnabled = StatusFilter.IsEnabled = SupplierFilter.IsEnabled = loaded && !busy;
        }
        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!loaded && !busy) await LoadOrders();
        }
        private async Task LoadOrders()
        {
            if (busy) return;
            busy = true;
            Loading.Visibility = Visibility.Visible;
            UpdateButtons();
            try
            {
                orders = await Task.Run(() => service.GetPurchaseOrders(currentUser));
                int drafts = 0, pending = 0, open = 0, received = 0;
                int? selectedSupplier = (SupplierFilter.SelectedItem as FilterOption)?.SupplierId;
                List<FilterOption> suppliers = new List<FilterOption>();
                suppliers.Add(new FilterOption { Label = "All suppliers" });
                HashSet<int> ids = new HashSet<int>();
                foreach (PurchaseOrder order in orders)
                {
                    if (PurchaseOrderApprovalRules.IsEditableStatus(order.Status)) drafts++;
                    if (order.Status == PurchaseOrderStatus.PendingApproval) pending++;
                    if (order.Status == PurchaseOrderStatus.Ordered || order.Status == PurchaseOrderStatus.PartiallyReceived) open++;
                    if (order.Status == PurchaseOrderStatus.Received) received++;
                    if (ids.Add(order.SupplierId)) suppliers.Add(new FilterOption { SupplierId = order.SupplierId, Label = order.SupplierNameSnapshot + " (#" + order.SupplierId + ")" });
                }
                TotalText.Text = orders.Count.ToString();
                DraftText.Text = drafts.ToString(); PendingText.Text = pending.ToString(); OpenText.Text = open.ToString(); ReceivedText.Text = received.ToString();
                SupplierFilter.ItemsSource = suppliers;
                SupplierFilter.SelectedIndex = 0;
                foreach (FilterOption supplier in suppliers)
                    if (supplier.SupplierId == selectedSupplier) { SupplierFilter.SelectedItem = supplier; break; }
                loaded = true;
                ApplyFilters();
            }
            catch (Exception)
            {
                loaded = false;
                orders.Clear();
                OrderTable.ItemsSource = null;
                TotalText.Text = DraftText.Text = PendingText.Text = OpenText.Text = ReceivedText.Text = "—";
                EmptyText.Text = "Unable to load purchase orders. Check the connection or sign in again.";
                EmptyText.Visibility = Visibility.Visible;
                ResultText.Text = "Data unavailable. Refresh to retry.";
            }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
        }
        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (ready && loaded && !busy) ApplyFilters();
        }
        private void ApplyFilters()
        {
            string search = SearchBox.Text.Trim();
            PurchaseOrderStatus? status = (StatusFilter.SelectedItem as FilterOption)?.Status;
            int? supplier = (SupplierFilter.SelectedItem as FilterOption)?.SupplierId;
            List<PurchaseOrder> filtered = new List<PurchaseOrder>();
            foreach (PurchaseOrder order in orders)
            {
                if (status.HasValue && order.Status != status.Value) continue;
                if (supplier.HasValue && order.SupplierId != supplier.Value) continue;
                if (!(order.PoNumber + " " + order.SupplierNameSnapshot).Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                filtered.Add(order);
            }
            OrderTable.ItemsSource = filtered;
            OrderTable.SelectedIndex = -1;
            ResultText.Text = "Showing " + filtered.Count + " of " + orders.Count + " purchase orders";
            EmptyText.Text = "No matching purchase orders.";
            EmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateButtons();
        }
        private void OrderTable_SelectionChanged(object sender, SelectionChangedEventArgs e) { UpdateButtons(); }
        private async void Refresh_Click(object sender, RoutedEventArgs e) { await LoadOrders(); }
        private async void Add_Click(object sender, RoutedEventArgs e) { await OpenOrder(0, false); }
        private PurchaseOrder? ActionOrder(object sender)
        {
            if (sender is FrameworkElement element) return element.DataContext as PurchaseOrder;
            return null;
        }
        private async void Details_Click(object sender, RoutedEventArgs e)
        {
            PurchaseOrder? order = ActionOrder(sender);
            if (order != null) await OpenOrder(order.PurchaseOrderId, true);
        }
        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            PurchaseOrder? order = ActionOrder(sender);
            if (order != null && CanPerform(order, "Edit"))
                await OpenOrder(order.PurchaseOrderId, false);
        }
        private async void Confirm_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Confirm");
        }
        private async void Approve_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Approve");
        }
        private async void Return_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Return");
        }
        private async void Reject_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Reject");
        }
        private async void CancelOrder_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Cancel");
        }
        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            await ChangeOrderStatus(ActionOrder(sender), "Submit");
        }
        private async Task ChangeOrderStatus(PurchaseOrder? row, string action)
        {
            if (busy || !loaded || row == null || !CanPerform(row, action)) return;
            bool needsConfirmationValidation = action == "Submit" || action == "Confirm" || action == "Approve";

            busy = true;
            Loading.Visibility = Visibility.Visible;
            UpdateButtons();
            bool refresh = false;
            try
            {
                // Load complete current header AND items; list rows contain only headers.
                PurchaseOrder original = await Task.Run(() => service.GetPurchaseOrder(currentUser, row.PurchaseOrderId));
                if (!IsLoaded) return;
                Loading.Visibility = Visibility.Collapsed;
                if (original.Status != row.Status || !CanPerform(original, action))
                {
                    refresh = true;
                    await ShowMessage("Order status changed", "The order has changed. Review the refreshed list before trying again.");
                }
                else
                {
                    // Returning or rejecting an invalid order must remain possible.
                    if (needsConfirmationValidation)
                    {
                        string error = PurchaseOrderValidationService.ValidateForConfirmation(original);
                        if (error != "") { await ShowMessage("Cannot " + action.ToLowerInvariant() + " order", error); return; }
                    }
                    PurchaseOrderStatusDialog dialog = new PurchaseOrderStatusDialog(original, action);
                    if (!ShowModal(dialog)) return;
                    string reason = dialog.Reason;
                    refresh = true;
                    Loading.Visibility = Visibility.Visible;
                    // Use the SAME snapshot reviewed in the dialog so the service rejects concurrent edits.
                    if (action == "Cancel") await Task.Run(() => service.CancelOrder(currentUser, original, reason));
                    else if (action == "Submit") await Task.Run(() => service.SubmitOrder(currentUser, original));
                    else if (action == "Confirm") await Task.Run(() => service.ConfirmOrder(currentUser, original, dialog.AcceptedVariances));
                    else if (action == "Approve") await Task.Run(() => service.ApproveOrder(currentUser, original, dialog.AcceptedVariances));
                    else if (action == "Return") await Task.Run(() => service.ReturnOrder(currentUser, original, reason));
                    else if (action == "Reject") await Task.Run(() => service.RejectOrder(currentUser, original, reason));
                    else throw new InvalidOperationException("Invalid purchase order action.");
                    Loading.Visibility = Visibility.Collapsed;
                }
            }
            catch (InvalidOperationException ex)
            {
                refresh = true;
                Loading.Visibility = Visibility.Collapsed;
                await ShowMessage("Action not allowed", ex.Message);
            }
            catch (Exception)
            {
                refresh = true;
                Loading.Visibility = Visibility.Collapsed;
                await ShowMessage("Unable to update purchase order", "The result could not be verified. Refresh the list before trying again.");
            }
            finally
            {
                busy = false;
                Loading.Visibility = Visibility.Collapsed;
                UpdateButtons();
            }
            if (refresh && IsLoaded) await LoadOrders();
        }
        private async void PageRoot_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (busy || !loaded || e.ChangedButton != MouseButton.Left) return;
            DependencyObject? node = e.OriginalSource as DependencyObject;
            bool insideTable = false;
            PurchaseOrder? clicked = null;
            while (node != null && node != PageRoot)
            {
                if (node is ScrollBar || node is DataGridColumnHeader || node is ButtonBase) return;
                if (node is DataGridRow row && ItemsControl.ItemsControlFromItemContainer(row) == OrderTable && row.Item is PurchaseOrder item)
                    clicked = item;
                if (node == OrderTable) { insideTable = true; break; }
                if (node is Visual || node is System.Windows.Media.Media3D.Visual3D) node = VisualTreeHelper.GetParent(node);
                else if (node is FrameworkContentElement content) node = content.Parent ?? ContentOperations.GetParent(content);
                else if (node is ContentElement ce) node = ContentOperations.GetParent(ce);
                else node = LogicalTreeHelper.GetParent(node);
            }
            if (!insideTable) return; // Do not clear a row before its toolbar action executes.
            if (clicked == null) { OrderTable.SelectedIndex = -1; return; }
            if (e.ClickCount == 2) { e.Handled = true; await OpenOrder(clicked.PurchaseOrderId, true); }
        }
        private async Task OpenOrder(int id, bool viewOnly)
        {
            if (busy || !loaded || (!viewOnly && !CanCreate)) return;
            busy = true; Loading.Visibility = Visibility.Visible; UpdateButtons();
            bool changed = false;
            try
            {
                PurchaseOrder original;
                if (id == 0) original = new PurchaseOrder { CreatedBy = currentUser.UserId };
                else original = await Task.Run(() => service.GetPurchaseOrder(currentUser, id));
                if (!viewOnly && id != 0 && !CanPerform(original, "Edit"))
                {
                    viewOnly = true;
                }
                List<Supplier> suppliers = new List<Supplier>();
                List<PurchaseOrderItem> configurations = new List<PurchaseOrderItem>();
                if (!viewOnly)
                {
                    suppliers = await Task.Run(() => service.GetActiveSuppliers(currentUser));
                    configurations = await Task.Run(() => service.GetAvailableConfigurations(currentUser));
                }
                string reviewReason = "";
                List<PurchaseOrderStatusHistory> history = new List<PurchaseOrderStatusHistory>();
                if (id > 0 && (viewOnly || original.Status == PurchaseOrderStatus.Returned || original.Status == PurchaseOrderStatus.Rejected))
                {
                    history = await Task.Run(() => service.GetOrderHistory(currentUser, id));
                    // A status action may have occurred between the two database reads.
                    long latestHistoryId = history.Count == 0 ? 0 : history[history.Count - 1].StatusHistoryId;
                    if (latestHistoryId != original.LatestStatusHistoryId)
                        throw new InvalidOperationException("The order history has changed. Close and reopen the order to see the latest details.");
                }
                if (original.Status == PurchaseOrderStatus.Returned || original.Status == PurchaseOrderStatus.Rejected)
                {
                    foreach (PurchaseOrderStatusHistory entry in history)
                    {
                        if (entry.StatusHistoryId == original.LatestStatusHistoryId && entry.NewStatus == original.Status)
                        {
                            reviewReason = entry.Reason ?? "";
                            break;
                        }
                    }
                }
                Loading.Visibility = Visibility.Collapsed;
                if (!IsLoaded) return;
                changed = ShowModal(new PurchaseOrderDialog(currentUser, original, viewOnly, suppliers, configurations, reviewReason, history));
            }
            catch (InvalidOperationException ex) { await ShowMessage("Unable to open order", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to open order", "Check the database connection and try again."); }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
            if (changed && IsLoaded) await LoadOrders();
        }
        private bool ShowModal(Window dialog)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null) return false;
            dialog.Owner = owner;
            Grid? root = owner.Content as Grid;
            Border overlay = new Border { Background = new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)) };
            if (root != null)
            {
                Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
                Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count));
                Panel.SetZIndex(overlay, int.MaxValue);
                root.Children.Add(overlay);
            }
            try { return dialog.ShowDialog() == true; }
            finally { if (root != null) root.Children.Remove(overlay); }
        }
        private async Task ShowMessage(string title, string message)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null || !IsLoaded) return;
            Wpf.Ui.Controls.MessageBox dialog = new Wpf.Ui.Controls.MessageBox();
            dialog.Owner = owner; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.ShowInTaskbar = false; dialog.Title = title;
            dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
            dialog.CloseButtonText = "OK";
            await dialog.ShowDialogAsync();
        }
    }
}
