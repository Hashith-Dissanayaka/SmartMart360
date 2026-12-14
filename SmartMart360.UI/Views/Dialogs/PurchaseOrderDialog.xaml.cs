using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class PurchaseOrderDialog : Window
    {
        private readonly User currentUser;
        private readonly PurchaseOrder original;
        private readonly bool readOnly;
        private readonly PurchaseOrderService service = new PurchaseOrderService();
        private readonly List<PurchaseOrderItem> items = new List<PurchaseOrderItem>();
        private readonly List<ConfigurationOption> configurations = new List<ConfigurationOption>();
        private bool ready, changing, saving, invalidDelivery;
        private int editingIndex = -1;
        private ConfigurationOption? selectedConfiguration;
        private bool dirty, savedSuccessfully;
        private bool DirectConfirmation => original.PurchaseOrderId == 0 && service.CanManagePurchaseOrders(currentUser);

        private class ConfigurationOption
        {
            public PurchaseOrderItem Item { get; set; } = new PurchaseOrderItem();
            public string Title { get; set; } = "";
            public string Details { get; set; } = "";
            public string AddedText { get; set; } = "";
        }
        public PurchaseOrderDialog(User user, PurchaseOrder order, bool viewOnly,
            List<Supplier> suppliers, List<PurchaseOrderItem> availableConfigurations, string reviewReason = "",
            List<PurchaseOrderStatusHistory>? history = null)
        {
            currentUser = user;
            original = order;
            readOnly = viewOnly || !service.CanCreatePurchaseOrders(user) ||
                (order.PurchaseOrderId != 0 && !PurchaseOrderApprovalRules.CanEdit(user.Role, user.UserId, order));
            InitializeComponent();
            foreach (PurchaseOrderItem item in original.Items) items.Add(CopyItem(item));
            foreach (PurchaseOrderItem item in availableConfigurations)
            {
                configurations.Add(new ConfigurationOption
                {
                    Item = item,
                    Title = item.ProductNameSnapshot + "  •  " + item.PurchaseUnitSnapshot + " = " + item.ConversionFactor.ToString("0.###") + " " + item.BaseUnitSnapshot,
                    Details = item.BarcodeSnapshot + "  •  Reference: Rs. " + item.ReferencePurchaseCost.ToString("N2")
                });
            }
            Heading.Text = readOnly ? "Purchase order details" : original.PurchaseOrderId == 0 ? "New purchase order" : (original.Status == PurchaseOrderStatus.Returned ? "Correct returned purchase order" : "Edit purchase order draft");
            Subtitle.Text = (original.PurchaseOrderId == 0 ? "PO number assigned on save" : original.PoNumber) + "  •  " + PurchaseOrderStatusText.ToDatabaseValue(original.Status);
            if (readOnly)
            {
                ReadOnlyHeader.Visibility = Visibility.Visible;
                HeaderEditor.Visibility = ItemEditorCard.Visibility = LineActions.Visibility = SaveButton.Visibility = Visibility.Collapsed;
                CancelButton.Content = "Close";
                ReadOnlyHeader.Text = "Supplier: " + original.SupplierNameSnapshot + "\nOrder date: " + original.OrderDate.ToString("yyyy-MM-dd HH:mm")
                    + "\nExpected delivery: " + DateText(original.ExpectedDeliveryDate) + "\nCredit days: " + original.CreditDays
                    + "\nDefault credit days: " + (original.DefaultCreditDaysSnapshot?.ToString() ?? "Not recorded")
                    + "\nCredit change reason: " + (original.CreditTermsChangeReason ?? "—")
                    + "\nNotes: " + (original.Notes ?? "—");
            }
            else
            {
                if (DirectConfirmation) SaveButton.Content = "Review & confirm order";
                else if (original.Status == PurchaseOrderStatus.Returned) SaveButton.Content = "Save corrections";
                SupplierBox.ItemsSource = suppliers;
                foreach (Supplier supplier in suppliers)
                    if (supplier.SupplierId == original.SupplierId) { SupplierBox.SelectedItem = supplier; break; }
                if (SupplierBox.SelectedItem is Supplier initialSupplier)
                {
                    DefaultCreditText.Text = "Default: " + initialSupplier.DefaultCreditDays + " days";
                    CreditBox.Text = original.CreditDays.ToString(CultureInfo.CurrentCulture);
                    CreditOverride.IsChecked = original.CreditDays != initialSupplier.DefaultCreditDays;
                    CreditReasonBox.Text = original.DefaultCreditDaysSnapshot == initialSupplier.DefaultCreditDays ? original.CreditTermsChangeReason ?? "" : "";
                    UpdateCreditControls();
                }
                DeliveryBox.SelectedDate = original.ExpectedDeliveryDate;
                NotesBox.Text = original.Notes ?? "";
                OrderDateText.Text = original.OrderDate.ToString("yyyy-MM-dd") + (original.PurchaseOrderId == 0 ? " (assigned on save)" : "");
            }
            if (original.PurchaseOrderId > 0)
            {
                AuditText.Text = "Created by user #" + original.CreatedBy + " • " + DateText(original.CreatedAt)
                    + "\nUpdated: " + DateText(original.UpdatedAt);
                if (original.ConfirmedAt.HasValue) AuditText.Text += "\nConfirmed by user #" + original.ConfirmedBy + " • " + DateText(original.ConfirmedAt);
                if (original.CancelledAt.HasValue) AuditText.Text += "\nCancelled by user #" + original.CancelledBy + " • " + DateText(original.CancelledAt) + "\nReason: " + original.CancellationReason;
                if (original.ClosedAt.HasValue) AuditText.Text += "\nClosed by user #" + original.ClosedBy + " • " + DateText(original.ClosedAt) + "\nReason: " + original.ClosureReason;
            }
            if (!string.IsNullOrWhiteSpace(reviewReason))
            {
                // Show the review reason near the heading so it is visible before editing.
                Subtitle.Text += "  •  Manager reason: " + reviewReason;
            }
            if (readOnly && original.PurchaseOrderId > 0)
                DisplayOrderHistory(history);
            ready = true;
            RefreshItems();
            ValidateEditor();
        }
        // Read-only presentation of the existing database audit entries.
        public class HistoryDisplayRow
        {
            public string Title { get; set; } = "";
            public string Metadata { get; set; } = "";
            public string Transition { get; set; } = "";
            public string Reason { get; set; } = "";
        }

        private void DisplayOrderHistory(List<PurchaseOrderStatusHistory>? history)
        {
            OrderHistoryCard.Visibility = Visibility.Visible;
            if (history == null || history.Count == 0)
            {
                HistoryEmptyText.Text = history == null ? "Order history was not loaded." : "No history has been recorded for this order.";
                HistoryEmptyText.Visibility = Visibility.Visible;
                return;
            }

            List<HistoryDisplayRow> rows = new List<HistoryDisplayRow>();
            foreach (PurchaseOrderStatusHistory entry in history)
            {
                string title = entry.EventType;
                if (entry.EventType == "Created") title = "Order created";
                else if (entry.EventType == "Submitted")
                    title = entry.PreviousStatus == PurchaseOrderStatus.Returned ? "Resubmitted for approval" : "Submitted for approval";
                else if (entry.EventType == "Approved")
                    title = entry.PreviousStatus == PurchaseOrderStatus.Draft && entry.NewStatus == PurchaseOrderStatus.Ordered
                        ? "Manager direct confirmation" : "Order approved";
                else if (entry.EventType == "Returned") title = "Returned for correction";
                else if (entry.EventType == "Rejected") title = "Order rejected";
                else if (entry.EventType == "Cancelled") title = "Order cancelled";
                else if (entry.EventType == "Closed") title = "Order closed";

                string actor = entry.ChangedByNameSnapshot ?? "";
                if (string.IsNullOrWhiteSpace(actor))
                    actor = entry.ChangedBy.HasValue ? "User #" + entry.ChangedBy.Value : "User not recorded";
                if (!string.IsNullOrWhiteSpace(entry.ChangedByRoleSnapshot))
                    actor += "  •  " + entry.ChangedByRoleSnapshot;

                string status = PurchaseOrderStatusText.ToDatabaseValue(entry.NewStatus);
                if (entry.PreviousStatus.HasValue)
                    status = PurchaseOrderStatusText.ToDatabaseValue(entry.PreviousStatus.Value) + " → " + status;
                else status = "Status: " + status;

                rows.Add(new HistoryDisplayRow
                {
                    Title = title,
                    Metadata = actor + "  •  " + DateText(entry.ChangedAt),
                    Transition = status,
                    Reason = string.IsNullOrWhiteSpace(entry.Reason) ? "" : "Reason / note: " + entry.Reason
                });
            }
            OrderHistoryItems.ItemsSource = rows;
            HistoryCountText.Text = rows.Count + (rows.Count == 1 ? " event" : " events");
        }

        private string DateText(DateTime? value)
        {
            if (value.HasValue) return value.Value.ToString("yyyy-MM-dd HH:mm");
            return "—";
        }
        private PurchaseOrderItem CopyItem(PurchaseOrderItem source)
        {
            return new PurchaseOrderItem
            {
                PurchaseOrderItemId = source.PurchaseOrderItemId,
                PurchaseOrderId = source.PurchaseOrderId,
                ProductId = source.ProductId,
                PurchaseUnitId = source.PurchaseUnitId,
                ProductNameSnapshot = source.ProductNameSnapshot,
                BarcodeSnapshot = source.BarcodeSnapshot,
                PurchaseUnitSnapshot = source.PurchaseUnitSnapshot,
                BaseUnitSnapshot = source.BaseUnitSnapshot,
                PurchaseAllowsDecimal = source.PurchaseAllowsDecimal,
                BaseAllowsDecimal = source.BaseAllowsDecimal,
                ConversionFactor = source.ConversionFactor,
                ReferencePurchaseCost = source.ReferencePurchaseCost,
                OrderedQuantity = source.OrderedQuantity,
                OrderedBaseQuantity = source.OrderedBaseQuantity,
                OrderPurchaseCost = source.OrderPurchaseCost,
                PriceChangeReason = source.PriceChangeReason,
                LineTotal = source.LineTotal
            };
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (Owner != null)
            {
                Width = Math.Min(Width, Math.Max(MinWidth, Owner.ActualWidth - 32));
                Height = Math.Min(Height, Math.Max(MinHeight, Owner.ActualHeight - 28));
            }
            if (SystemParameters.ClientAreaAnimation)
            {
                Duration duration = new Duration(TimeSpan.FromMilliseconds(220));
                DialogCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, duration));
            }
        }
        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (saving) { e.Cancel = true; return; }
            if (readOnly || savedSuccessfully || (!dirty && !PendingItem())) return;
            MessageBoxResult answer = System.Windows.MessageBox.Show(this,
                "Discard the unsaved purchase order changes? Saved database records will not be changed.",
                "Discard changes?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) e.Cancel = true;
        }
        private void Cancel_Click(object sender, RoutedEventArgs e) { if (!saving) Close(); }
        private void Supplier_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || changing || readOnly) return;
            if (items.Count > 0 || PendingItem())
            {
                changing = true;
                SupplierBox.SelectedItem = e.RemovedItems.Count > 0 ? e.RemovedItems[0] : null;
                changing = false;
                System.Windows.MessageBox.Show(this, "Remove all order items and clear the item editor before changing the supplier. For a saved order, save the empty draft first.", "Supplier change", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            dirty = true;
            changing = true;
            CreditOverride.IsChecked = false;
            CreditReasonBox.Text = "";
            if (SupplierBox.SelectedItem is Supplier supplier)
            {
                DefaultCreditText.Text = "Default: " + supplier.DefaultCreditDays + " days";
                CreditBox.Text = supplier.DefaultCreditDays.ToString(CultureInfo.CurrentCulture);
            }
            else { DefaultCreditText.Text = "Select a supplier"; CreditBox.Text = ""; }
            UpdateCreditControls();
            changing = false;
            ValidateEditor();
        }
        private void UpdateCreditControls()
        {
            CreditBox.IsReadOnly = CreditOverride.IsChecked != true;
            CreditReasonPanel.Visibility = CreditOverride.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
        private void CreditOverride_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || changing || readOnly) return;
            changing = true;
            UpdateCreditControls();
            if (CreditOverride.IsChecked != true)
            {
                CreditReasonBox.Text = "";
                if (SupplierBox.SelectedItem is Supplier supplier) CreditBox.Text = supplier.DefaultCreditDays.ToString(CultureInfo.CurrentCulture);
            }
            dirty = true;
            changing = false;
            ValidateEditor();
        }
        private void UpdatePriceControls()
        {
            CostBox.IsReadOnly = PriceOverride.IsChecked != true;
            PriceReasonPanel.Visibility = PriceOverride.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
        private void PriceOverride_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || changing || readOnly) return;
            changing = true;
            UpdatePriceControls();
            if (PriceOverride.IsChecked != true)
            {
                PriceReasonBox.Text = "";
                if (selectedConfiguration != null) CostBox.Text = selectedConfiguration.Item.ReferencePurchaseCost.ToString("0.00", CultureInfo.CurrentCulture);
            }
            changing = false;
            ValidateEditor();
        }
        private void ResetPriceOverride()
        {
            PriceOverride.IsChecked = false;
            PriceReasonBox.Text = "";
            UpdatePriceControls();
        }
        private void Header_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || changing || readOnly) return;
            dirty = true;
            if (sender == DeliveryBox) invalidDelivery = false;
            ValidateEditor();
        }
        private void Delivery_DateValidationError(object sender, DatePickerDateValidationErrorEventArgs e)
        {
            e.ThrowException = false;
            invalidDelivery = true;
            if (ready && !readOnly) dirty = true;
            if (ready) ValidateEditor();
        }
        private void ClearDelivery_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            changing = true;
            dirty = true;
            DeliveryBox.SelectedDate = null;
            DeliveryBox.Text = "";
            invalidDelivery = false;
            changing = false;
            ValidateEditor();
        }
        private bool AlreadyAdded(ConfigurationOption option)
        {
            for (int i = 0; i < items.Count; i++)
                if (i != editingIndex && items[i].PurchaseUnitId == option.Item.PurchaseUnitId) return true;
            return false;
        }
        private void ShowResults(bool browseAll)
        {
            string query = ProductSearch.Text.Trim();
            if (!browseAll && query.Length == 0)
            {
                ResultsPanel.Visibility = Visibility.Collapsed;
                SearchResults.ItemsSource = null;
                return;
            }
            List<ConfigurationOption> filtered = new List<ConfigurationOption>();
            bool exactBarcode = false;
            if (query.Length > 0)
                foreach (ConfigurationOption option in configurations)
                    if (string.Equals(option.Item.BarcodeSnapshot, query, StringComparison.OrdinalIgnoreCase))
                    { exactBarcode = true; break; }
            foreach (ConfigurationOption option in configurations)
            {
                if (exactBarcode)
                {
                    if (!string.Equals(option.Item.BarcodeSnapshot, query, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (!option.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !option.Item.BarcodeSnapshot.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                filtered.Add(new ConfigurationOption
                {
                    Item = option.Item,
                    Title = option.Title,
                    Details = option.Details,
                    AddedText = AlreadyAdded(option) ? "Already added — edit the existing line" : ""
                });
            }
            SearchResults.ItemsSource = filtered;
            SearchResults.SelectedIndex = filtered.Count > 0 ? 0 : -1;
            ResultsText.Text = filtered.Count == 0 ? "No matching active purchase configurations." : filtered.Count + " matching configuration(s) — click or press Enter";
            ResultsPanel.Visibility = Visibility.Visible;
        }
        private void ProductSearch_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready || changing || readOnly || saving) return;
            ShowResults(false);
            ValidateEditor();
        }
        private void ProductSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (!ready || readOnly || saving) return;
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                if (ResultsPanel.Visibility != Visibility.Visible) ShowResults(true);
                else if (SearchResults.Items.Count > 0)
                {
                    int next = SearchResults.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                    SearchResults.SelectedIndex = Math.Max(0, Math.Min(SearchResults.Items.Count - 1, next));
                }
                if (SearchResults.SelectedItem != null) SearchResults.ScrollIntoView(SearchResults.SelectedItem);
                ValidateEditor();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (ResultsPanel.Visibility != Visibility.Visible) ShowResults(true);
                if (SearchResults.SelectedItem is ConfigurationOption option) SelectConfiguration(option);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ResultsPanel.Visibility = Visibility.Collapsed;
                ValidateEditor();
                e.Handled = true;
            }
        }
        private void SearchResults_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && SearchResults.SelectedItem is ConfigurationOption option)
            { SelectConfiguration(option); e.Handled = true; }
            else if (e.Key == Key.Escape)
            { ResultsPanel.Visibility = Visibility.Collapsed; ProductSearch.Focus(); ValidateEditor(); e.Handled = true; }
        }
        private void SearchResults_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source &&
                ItemsControl.ContainerFromElement(SearchResults, source) is ListBoxItem row &&
                row.Content is ConfigurationOption option)
            { SelectConfiguration(option); e.Handled = true; }
        }
        private void UpdateSelectedDisplay()
        {
            SearchPanel.Visibility = selectedConfiguration == null ? Visibility.Visible : Visibility.Collapsed;
            SelectedPanel.Visibility = selectedConfiguration == null ? Visibility.Collapsed : Visibility.Visible;
            ResultsPanel.Visibility = Visibility.Collapsed;
            if (selectedConfiguration != null)
            {
                SelectedTitle.Text = selectedConfiguration.Title;
                SelectedDetails.Text = selectedConfiguration.Details;
                QuantityLabel.Text = "Purchase quantity (" + selectedConfiguration.Item.PurchaseUnitSnapshot + ") *";
            }
            else QuantityLabel.Text = "Purchase quantity *";
        }
        private void SelectConfiguration(ConfigurationOption option)
        {
            if (readOnly || saving) return;
            if (AlreadyAdded(option))
            {
                ResultsText.Text = "Already in this order. Select another configuration or clear the editor and edit the existing line.";
                return;
            }
            changing = true;
            selectedConfiguration = option;
            ProductSearch.Text = "";
            QuantityBox.Text = "1";
            CostBox.Text = option.Item.ReferencePurchaseCost.ToString("0.00", CultureInfo.CurrentCulture);
            ResetPriceOverride();
            ReviewText.Text = "";
            UpdateSelectedDisplay();
            changing = false;
            ValidateEditor();
            QuantityBox.Focus(); QuantityBox.SelectAll();
        }
        private void ChangeConfiguration_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            changing = true;
            selectedConfiguration = null;
            ProductSearch.Text = "";
            QuantityBox.Text = CostBox.Text = "";
            ResetPriceOverride();
            ReviewText.Text = "";
            UpdateSelectedDisplay();
            changing = false;
            ValidateEditor();
            ProductSearch.Focus();
            ShowResults(true);
            ValidateEditor();
        }
        private void Quantity_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && selectedConfiguration != null)
            {
                if (CostBox.IsReadOnly && AddItemButton.IsEnabled) AddItem_Click(AddItemButton, new RoutedEventArgs());
                else if (CostBox.IsReadOnly) PriceOverride.Focus();
                else { CostBox.Focus(); CostBox.SelectAll(); }
                e.Handled = true;
            }
        }
        private void Cost_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { if (AddItemButton.IsEnabled) AddItem_Click(AddItemButton, new RoutedEventArgs()); e.Handled = true; }
        }
        private void Item_Changed(object sender, TextChangedEventArgs e) { if (ready && !changing) ValidateEditor(); }
        private bool PendingItem()
        {
            return editingIndex >= 0 || selectedConfiguration != null || ProductSearch.Text.Trim().Length > 0 || QuantityBox.Text.Trim() != "" || CostBox.Text.Trim() != "";
        }
        private bool TryItem(out PurchaseOrderItem? item, out string error)
        {
            item = null;
            if (!(selectedConfiguration is ConfigurationOption option)) { error = "Select a purchase configuration."; return false; }
            if (!decimal.TryParse(QuantityBox.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal quantity)) { error = "Enter a valid purchase quantity."; return false; }
            if (!decimal.TryParse(CostBox.Text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal cost)) { error = "Enter a valid purchase cost."; return false; }
            PurchaseOrderItem candidate = CopyItem(option.Item);
            candidate.OrderedQuantity = quantity;
            candidate.OrderPurchaseCost = cost;
            if (PurchaseOrderVarianceRules.NeedsPriceReview(candidate) && PriceOverride.IsChecked != true)
            { error = "Enable supplier price change and provide a reason."; return false; }
            candidate.PriceChangeReason = PurchaseOrderVarianceRules.NeedsPriceReview(candidate) ? PriceReasonBox.Text.Trim() : null;
            error = PurchaseOrderValidationService.ValidateItem(candidate);
            if (error != "") return false;
            error = PurchaseOrderVarianceRules.ValidatePrice(candidate);
            if (error != "") return false;
            for (int i = 0; i < items.Count; i++)
            {
                if (i != editingIndex && items[i].PurchaseUnitId == candidate.PurchaseUnitId)
                { error = "This configuration is already in the order. Edit the existing line instead."; return false; }
            }
            try
            {
                candidate.OrderedBaseQuantity = PurchaseOrderCalculationService.CalculateBaseQuantity(quantity, candidate.ConversionFactor);
                candidate.LineTotal = PurchaseOrderCalculationService.CalculateLineTotal(quantity, cost);
                List<PurchaseOrderItem> proposed = new List<PurchaseOrderItem>(items);
                if (editingIndex >= 0) proposed[editingIndex] = candidate; else proposed.Add(candidate);
                PurchaseOrderCalculationService.CalculateOrderTotal(proposed);
            }
            catch (ArgumentException) { error = "The calculated quantity or total exceeds the supported range."; return false; }
            catch (OverflowException) { error = "The calculated quantity or total exceeds the supported range."; return false; }
            item = candidate;
            return true;
        }
        private bool TryDraft(out PurchaseOrder draft, out string error)
        {
            draft = new PurchaseOrder
            {
                PurchaseOrderId = original.PurchaseOrderId,
                PoNumber = original.PoNumber,
                CreatedBy = original.PurchaseOrderId == 0 ? currentUser.UserId : original.CreatedBy,
                Status = original.Status,
                OrderDate = original.OrderDate,
                ExpectedDeliveryDate = DeliveryBox.SelectedDate,
                Notes = NotesBox.Text
            };
            if (!(SupplierBox.SelectedItem is Supplier supplier)) { error = "Select an active supplier."; return false; }
            draft.SupplierId = supplier.SupplierId; draft.SupplierNameSnapshot = supplier.SupplierName;
            if (!int.TryParse(CreditBox.Text.Trim(), out int credit)) { error = "Enter whole-number credit days (0–365)."; return false; }
            draft.CreditDays = credit;
            draft.DefaultCreditDaysSnapshot = supplier.DefaultCreditDays;
            if (credit != supplier.DefaultCreditDays && CreditOverride.IsChecked != true)
            { error = "Enable the payment terms change request."; return false; }
            draft.CreditTermsChangeReason = credit != supplier.DefaultCreditDays ? CreditReasonBox.Text.Trim() : null;
            if (invalidDelivery || (!string.IsNullOrWhiteSpace(DeliveryBox.Text) && !DeliveryBox.SelectedDate.HasValue)) { error = "Enter a valid delivery date or clear it."; return false; }
            foreach (PurchaseOrderItem item in items) draft.Items.Add(CopyItem(item));
            error = PurchaseOrderValidationService.ValidateDraft(draft);
            if (error == "") error = PurchaseOrderVarianceRules.Validate(draft);
            return error == "";
        }
        private string SignedNumber(decimal value, string prefix)
        {
            string sign = "";
            if (value > 0) sign = "+";
            else if (value < 0) sign = "−";
            return sign + prefix + Math.Abs(value).ToString("N2");
        }
        private void ShowText(TextBlock block, string value)
        {
            block.Text = value;
            block.Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
        }
        private void ValidateEditor()
        {
            if (!ready || changing || readOnly || saving) return;
            bool pending = PendingItem();
            bool valid = TryItem(out _, out string itemError);
            bool searching = selectedConfiguration == null && editingIndex < 0 && QuantityBox.Text.Trim() == "" && CostBox.Text.Trim() == "";
            ShowText(ItemError, pending && !searching ? itemError : "");
            AddItemButton.Content = editingIndex < 0 ? "Add item" : "Update item";
            AddItemButton.IsEnabled = valid;
            ClearItemButton.IsEnabled = pending || ResultsPanel.Visibility == Visibility.Visible;
            ReferenceText.Text = "Select a configuration to see conversion and quantity rules.";
            CalculationPanel.Visibility = Visibility.Collapsed;
            ShowText(PriceWarningText, "");
            ShowText(ReviewText, ReviewText.Text);
            if (selectedConfiguration is ConfigurationOption option)
            {
                if (option.Item.ReferencePurchaseCost == 0) ShowText(PriceWarningText, "No reference price — enter a supplier quote and reason for Manager review.");
                ReferenceText.Text = "1 " + option.Item.PurchaseUnitSnapshot + " = " + option.Item.ConversionFactor.ToString("0.###") + " " + option.Item.BaseUnitSnapshot + (option.Item.PurchaseAllowsDecimal ? "  •  Decimal quantity allowed" : "  •  Whole quantities only");
            }
            UpdateCalculationPreview();
            bool headerValid = TryDraft(out PurchaseOrder draft, out string headerError);
            if (headerValid && DirectConfirmation)
            {
                headerError = PurchaseOrderValidationService.ValidateForConfirmation(draft);
                headerValid = headerError == "";
            }
            ValidationText.SetResourceReference(TextBlock.ForegroundProperty, headerValid && pending ? "WarningColor" : "DangerColor");
            string message = "";
            if (!headerValid) message = headerError;
            else if (pending) message = "Add/update the pending item, or clear its editor before saving.";
            ShowText(ValidationText, message);
            SaveButton.IsEnabled = headerValid && !pending;
            UpdateLineActions();
        }
        // Display-only calculations must not depend on the mandatory price change reason.
        // TryItem still performs all validation before Add/Update and Save.
        private void UpdateCalculationPreview()
        {
            if (!(selectedConfiguration is ConfigurationOption option)) return;

            PurchaseOrderItem item = option.Item;
            CalculationPanel.Visibility = Visibility.Visible;
            ReferenceCostText.Text = "Rs. " + item.ReferencePurchaseCost.ToString("N2");
            CalculationText.Text = "—";
            LineTotalText.Text = "—";
            PriceDifferenceText.Text = "—";
            PercentText.Text = "";
            PriceDifferenceText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor");

            bool validCost = decimal.TryParse(CostBox.Text.Trim(), NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture, out decimal cost)
                && PurchaseOrderCalculationService.IsValidPurchaseCost(cost) && cost > 0;

            if (validCost && PurchaseOrderCalculationService.IsValidPurchaseCost(item.ReferencePurchaseCost))
            {
                if (item.ReferencePurchaseCost == 0)
                {
                    PriceDifferenceText.Text = "No reference price";
                    PercentText.Text = "Not comparable";
                    ShowText(PriceWarningText, "No reference price — Manager review required.");
                }
                else
                {
                    decimal difference = PurchaseOrderCalculationService.CalculatePriceDifference(item.ReferencePurchaseCost, cost);
                    PriceDifferenceText.Text = SignedNumber(difference, "Rs. ");
                    string color = "SecondaryTextColor";
                    if (difference > 0) color = "WarningColor";
                    else if (difference < 0) color = "SuccessColor";
                    PriceDifferenceText.SetResourceReference(TextBlock.ForegroundProperty, color);
                    PercentText.Text = SignedNumber(difference / item.ReferencePurchaseCost * 100m, "") + "%";
                    if (difference != 0) ShowText(PriceWarningText, "Manager review required for this price change.");
                }
            }

            bool validQuantity = decimal.TryParse(QuantityBox.Text.Trim(), NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture, out decimal quantity)
                && PurchaseOrderCalculationService.IsValidPositiveQuantity(quantity)
                && (item.PurchaseAllowsDecimal || quantity == decimal.Truncate(quantity));
            if (!validQuantity) return;

            try
            {
                decimal baseQuantity = PurchaseOrderCalculationService.CalculateBaseQuantity(quantity, item.ConversionFactor);
                if (!item.BaseAllowsDecimal && baseQuantity != decimal.Truncate(baseQuantity)) return;
                CalculationText.Text = baseQuantity.ToString("0.###") + " " + item.BaseUnitSnapshot;
                if (validCost)
                    LineTotalText.Text = "Rs. " + PurchaseOrderCalculationService.CalculateLineTotal(quantity, cost).ToString("N2");
            }
            catch (ArgumentException) { }
            catch (OverflowException) { }
        }
        private void UpdateLineActions()
        {
            if (!ready) return;
            bool enabled = !readOnly && !saving && !PendingItem() && ItemTable.SelectedItem is PurchaseOrderItem;
            EditItemButton.IsEnabled = RemoveItemButton.IsEnabled = enabled;
        }
        private void ItemTable_SelectionChanged(object sender, SelectionChangedEventArgs e) { UpdateLineActions(); }
        private void RefreshItems()
        {
            ItemTable.ItemsSource = null;
            ItemTable.ItemsSource = items;
            ItemTable.SelectedIndex = -1;
            LineCountText.Text = items.Count + " order item(s)";
            decimal total = 0;
            if (readOnly) total = original.OrderTotal;
            else foreach (PurchaseOrderItem item in items) total += item.LineTotal;
            TotalText.Text = "Order total: Rs. " + total.ToString("N2");
            UpdateLineActions();
        }
        private void ClearEditor()
        {
            changing = true; editingIndex = -1; ReviewText.Text = "";
            ProductSearch.Text = ""; selectedConfiguration = null; SearchResults.ItemsSource = null; UpdateSelectedDisplay();
            QuantityBox.Text = CostBox.Text = "";
            ResetPriceOverride();
            changing = false;
            ValidateEditor();
        }
        private void ClearItem_Click(object sender, RoutedEventArgs e) { if (!readOnly && !saving) { ClearEditor(); ProductSearch.Focus(); } }
        private void AddItem_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            if (!TryItem(out PurchaseOrderItem? item, out string error) || item == null) { ShowText(ItemError, error); return; }
            if (editingIndex >= 0) items[editingIndex] = item; else items.Add(item);
            dirty = true; ClearEditor(); RefreshItems(); ValidateEditor(); ProductSearch.Focus();
        }
        private void EditItem_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving || PendingItem() || !(ItemTable.SelectedItem is PurchaseOrderItem item)) return;
            editingIndex = items.IndexOf(item);
            changing = true; ProductSearch.Text = ""; selectedConfiguration = null;
            foreach (ConfigurationOption option in configurations)
                if (option.Item.PurchaseUnitId == item.PurchaseUnitId && option.Item.ProductId == item.ProductId) { selectedConfiguration = option; break; }
            QuantityBox.Text = item.OrderedQuantity.ToString("0.###", CultureInfo.CurrentCulture);
            CostBox.Text = item.OrderPurchaseCost.ToString("0.00", CultureInfo.CurrentCulture);
            PriceOverride.IsChecked = selectedConfiguration != null &&
                (selectedConfiguration.Item.ReferencePurchaseCost == 0 || item.OrderPurchaseCost != selectedConfiguration.Item.ReferencePurchaseCost);
            PriceReasonBox.Text = selectedConfiguration != null && selectedConfiguration.Item.ReferencePurchaseCost == item.ReferencePurchaseCost && selectedConfiguration.Item.ConversionFactor == item.ConversionFactor ? item.PriceChangeReason ?? "" : "";
            UpdatePriceControls();
            UpdateSelectedDisplay();
            changing = false;
            if (selectedConfiguration is ConfigurationOption current)
            {
                PurchaseOrderItem latest = current.Item;
                if (latest.ProductNameSnapshot != item.ProductNameSnapshot || latest.BarcodeSnapshot != item.BarcodeSnapshot
                    || latest.PurchaseUnitSnapshot != item.PurchaseUnitSnapshot || latest.BaseUnitSnapshot != item.BaseUnitSnapshot
                    || latest.ConversionFactor != item.ConversionFactor || latest.ReferencePurchaseCost != item.ReferencePurchaseCost
                    || latest.PurchaseAllowsDecimal != item.PurchaseAllowsDecimal || latest.BaseAllowsDecimal != item.BaseAllowsDecimal)
                    ReviewText.Text = "Configuration details changed since the draft was saved. Review the current conversion, quantity rules and reference cost before updating this line.";
            }
            ValidateEditor();
            if (selectedConfiguration == null) { ShowText(ItemError, "The old configuration is no longer available. Select a replacement or clear the editor and remove the line."); ProductSearch.Focus(); }
            else { QuantityBox.Focus(); QuantityBox.SelectAll(); }
        }
        private void RemoveItem_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving || PendingItem() || !(ItemTable.SelectedItem is PurchaseOrderItem item)) return;
            items.Remove(item); dirty = true; RefreshItems(); ValidateEditor();
        }
        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving || PendingItem()) return;
            if (!TryDraft(out PurchaseOrder draft, out string error)) { ShowText(ValidationText, error); return; }
            bool directConfirm = DirectConfirmation;
            bool acceptedVariances = false;
            if (directConfirm)
            {
                error = PurchaseOrderValidationService.ValidateForConfirmation(draft);
                if (error != "") { ShowText(ValidationText, error); return; }
                PurchaseOrderCalculationService.RecalculateOrder(draft);
                // Review the exact snapshot before opening any write transaction.
                PurchaseOrderStatusDialog review = new PurchaseOrderStatusDialog(draft, "Confirm");
                review.Owner = this;
                if (review.ShowDialog() != true) return;
                acceptedVariances = review.AcceptedVariances;
            }
            saving = true;
            FormBody.IsEnabled = SaveButton.IsEnabled = CancelButton.IsEnabled = false;
            SaveProgress.Visibility = Visibility.Visible;
            ShowText(ValidationText, "");
            bool saved = false;
            try
            {
                PurchaseOrder result;
                if (directConfirm) result = await Task.Run(() => service.AddConfirmedOrder(currentUser, draft, acceptedVariances));
                else if (draft.PurchaseOrderId == 0) result = await Task.Run(() => service.AddDraft(currentUser, draft));
                else result = await Task.Run(() => service.UpdateDraft(currentUser, draft, original));
                saved = true;
            }
            catch (InvalidOperationException ex) { error = ex.Message; }
            catch (Exception) { error = "Unable to save purchase order. Check the database connection and try again."; }
            finally
            {
                saving = false; FormBody.IsEnabled = CancelButton.IsEnabled = true;
                SaveProgress.Visibility = Visibility.Collapsed;
            }
            if (saved) { savedSuccessfully = true; DialogResult = true; }
            else { ValidateEditor(); ValidationText.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor"); ShowText(ValidationText, error); }
        }
    }
}
