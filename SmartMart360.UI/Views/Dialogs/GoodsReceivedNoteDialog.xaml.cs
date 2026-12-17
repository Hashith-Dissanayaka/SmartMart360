using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class GoodsReceivedNoteDialog : Window
    {
        private readonly User user;
        private readonly GoodsReceivedNote note;
        private readonly List<ReceiptOrderLine> lines;
        private readonly GoodsReceivingService service = new();
        private readonly bool editable;
        private bool ready, busy, saved, editorDirty, updatingEditor;
        private GoodsReceivedItem? editing;
        private ReceiptOrderLine? activeLine;
        private int receivingUnitIndex;
        private bool invalidReceivedDate, invalidExpiryDate;
        public GoodsReceivedNoteDialog(User currentUser, GoodsReceivedNote receipt, List<ReceiptOrderLine> orderLines, bool requestEdit)
        {
            user = currentUser; note = receipt; lines = orderLines;
            editable = requestEdit && (note.GrnId == 0 || GoodsReceivingRules.CanEdit(user.Role, user.UserId, note));
            InitializeComponent();
            Heading.Text = note.GrnId == 0 ? "New goods receipt" : note.GrnNumber;
            Subtitle.Text = editable ? "1. Enter delivery details.  2. Add batches.  3. Review and confirm." : "Read-only receipt details";
            StatusText.Text = note.Status;
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, note.Status == "Completed" ? "SuccessColor" : note.Status == "Cancelled" ? "DangerColor" : "WarningColor");
            OrderInfo.Text = $"{note.PoNumber}  •  {note.SupplierName}  •  Approved credit terms: {note.CreditDays} days";
            ReferenceBox.Text = note.DeliveryReference; InvoiceBox.Text = note.InvoiceNumber ?? ""; NotesBox.Text = note.Notes ?? ""; ReceivedDateBox.SelectedDate = note.ReceivedDate.Date;
            AuditText.Text = note.GrnId == 0 ? "Created by: " + user.FullName : $"Created by: {note.CreatorName}  •  {note.CreatedAt:yyyy-MM-dd HH:mm:ss}";
            if (note.ConfirmedAt.HasValue) AuditText.Text += $"\nConfirmed by: {note.ConfirmerName}  •  {note.ConfirmedAt:yyyy-MM-dd HH:mm:ss}";
            if (note.CancelledAt.HasValue) AuditText.Text += $"\nCancelled by: {note.CancelledByName}  •  {note.CancelledAt:yyyy-MM-dd HH:mm:ss}";
            if (!string.IsNullOrWhiteSpace(note.CancellationReason)) AuditText.Text += "\nCancellation reason: " + note.CancellationReason;
            OrderLinesTable.ItemsSource = lines;
            ItemPicker.ItemsSource = lines;
            ReferenceBox.IsReadOnly = InvoiceBox.IsReadOnly = NotesBox.IsReadOnly = !editable;
            ReceivedDateBox.IsEnabled = editable;
            ReceivedDateBox.DisplayDateEnd = DateTime.Today;
            EditorPanel.Visibility = BatchActions.Visibility = SaveButton.Visibility = ConfirmButton.Visibility = editable ? Visibility.Visible : Visibility.Collapsed;
            ready = true; ResetEditor(); RefreshBatches();
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Width = Math.Min(Width, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 35));
            Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 45));
        }
        private static string Number(decimal value) => value.ToString("0.############################", CultureInfo.CurrentCulture);
        private static decimal ReadDecimal(string text, string name, bool blankZero = false)
        {
            if (blankZero && string.IsNullOrWhiteSpace(text)) return 0;
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out var value)) throw new InvalidOperationException("Enter a valid " + name + " without thousands separators.");
            return value;
        }
        private DateTime ReadReceivedDate()
        {
            if (invalidReceivedDate || !ReceivedDateBox.SelectedDate.HasValue)
                throw new InvalidOperationException("Choose a valid received date from the calendar.");
            return ReceivedDateBox.SelectedDate.Value.Date;
        }
        private DateTime? ReadExpiryDate()
        {
            if (invalidExpiryDate) throw new InvalidOperationException("Choose a valid expiry date or clear it.");
            return ExpiryBox.SelectedDate?.Date;
        }
        private void ReceivedDate_Changed(object sender, SelectionChangedEventArgs e)
        {
            invalidReceivedDate = false;
            if (ready && !updatingEditor) { MessageText.Text = ""; UpdatePreview(); }
        }
        private void Expiry_Changed(object sender, SelectionChangedEventArgs e)
        {
            invalidExpiryDate = false;
            if (!ready || updatingEditor) return;
            editorDirty = true; MessageText.Text = ""; UpdatePreview();
        }
        private void Date_Invalid(object sender, DatePickerDateValidationErrorEventArgs e)
        {
            e.ThrowException = false;
            if (sender == ReceivedDateBox) invalidReceivedDate = true;
            else { invalidExpiryDate = true; if (ready && !updatingEditor) editorDirty = true; }
            if (ready) { MessageText.Text = "Invalid date. Choose a valid date using the calendar."; UpdatePreview(); }
        }
        private void ClearExpiry_Click(object sender, RoutedEventArgs e)
        {
            ExpiryBox.SelectedDate = null; ExpiryBox.Text = ""; invalidExpiryDate = false;
            editorDirty = true; UpdatePreview();
        }
        private decimal ReceivingFactor(ReceiptOrderLine line, int index) => index == 0 ? line.OrderItem.ConversionFactor : 1m;
        private decimal ReadReceivedQuantity(ReceiptOrderLine line) => ReadDecimal(QuantityBox.Text, "delivered quantity") * ReceivingFactor(line, receivingUnitIndex);
        private static int DefaultReceivingIndex(ReceiptOrderLine line) => line.OrderItem.PurchaseUnitSnapshot != line.OrderItem.BaseUnitSnapshot || line.OrderItem.ConversionFactor != 1m ? 1 : 0;
        private decimal DraftRemaining(ReceiptOrderLine line) => line.Remaining - note.Items.Where(x => x != editing && x.PurchaseOrderItemId == line.OrderItem.PurchaseOrderItemId).Sum(x => x.AcceptedQuantity);
        private void ResetEditor()
        {
            updatingEditor = true; editing = null; activeLine = null; ItemPicker.SelectedIndex = -1;
            ClearInputs();
            // Start with the first product that still has an unallocated balance.
            // All products remain selectable, including fully allocated lines for legitimate rejected deliveries.
            if (editable) activeLine = lines.FirstOrDefault(line => DraftRemaining(line) > 0);
            ItemPicker.SelectedItem = activeLine;
            OrderLinesTable.SelectedItem = activeLine;
            ItemPicker.IsEnabled = editable;
            ConfigureItem(activeLine, activeLine == null ? 0 : DefaultReceivingIndex(activeLine));
            ApplyBatchButton.Content = "+ Add batch"; editorDirty = false; updatingEditor = false; UpdatePreview();
        }
        private void ClearInputs()
        {
            QuantityBox.Clear(); RejectedBox.Text = "0"; CostBox.Clear(); BatchBox.Clear();
            ExpiryBox.SelectedDate = null; ExpiryBox.Text = ""; invalidExpiryDate = false;
            RejectReasonBox.Clear(); PriceReasonBox.Clear();
        }
        private void ConfigureItem(ReceiptOrderLine? line, int index)
        {
            ReceivingUnitPicker.Items.Clear(); receivingUnitIndex = 0;
            if (line == null)
            {
                ReceivingUnitPicker.IsEnabled = false; ItemInfo.Text = "Select an order item to start.";
                ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, "TextColor");
                QuantityLabel.Text = "Delivered *"; RejectedLabel.Text = "Rejected"; CostLabel.Text = "Actual cost / buy unit *";
                CostHint.Text = ""; ExpiryLabel.Text = "Expiry date"; UnitGuide.Text = ""; FillRemainingButton.IsEnabled = false; return;
            }
            var item = line.OrderItem;
            ReceivingUnitPicker.Items.Add(item.PurchaseUnitSnapshot);
            if (item.PurchaseUnitSnapshot != item.BaseUnitSnapshot || item.ConversionFactor != 1m) ReceivingUnitPicker.Items.Add(item.BaseUnitSnapshot + " (base unit)");
            receivingUnitIndex = Math.Min(index, ReceivingUnitPicker.Items.Count - 1);
            ReceivingUnitPicker.SelectedIndex = receivingUnitIndex;
            ReceivingUnitPicker.IsEnabled = ReceivingUnitPicker.Items.Count > 1;
            CostBox.Text = Number(item.OrderPurchaseCost); SetItemInfo(line);
        }
        private void OrderLinesTable_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updatingEditor || !editable || busy || e.Source != OrderLinesTable) return;
            var next = OrderLinesTable.SelectedItem as ReceiptOrderLine;
            // Editing an existing batch must never change its original purchase order item.
            if (editing != null || next == null)
            {
                updatingEditor = true; OrderLinesTable.SelectedItem = activeLine; updatingEditor = false;
                return;
            }
            // Use the existing product-switch validation and unsaved-input confirmation.
            ItemPicker.SelectedItem = next;
        }
        private void ItemPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updatingEditor || !editable || busy) return;
            var next = ItemPicker.SelectedItem as ReceiptOrderLine;
            if (next == activeLine) return;
            if (editing != null || (editorDirty && MessageBox.Show(this, "Switching products clears the current un-applied batch fields. Continue?", "Change product", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes))
            {
                updatingEditor = true;
                ItemPicker.SelectedItem = activeLine; OrderLinesTable.SelectedItem = activeLine;
                updatingEditor = false; return;
            }
            updatingEditor = true; activeLine = next; OrderLinesTable.SelectedItem = next;
            ClearInputs(); ConfigureItem(next, next == null ? 0 : DefaultReceivingIndex(next));
            editorDirty = false; updatingEditor = false; UpdatePreview();
        }
        private void ReceivingUnit_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updatingEditor || activeLine == null || ReceivingUnitPicker.SelectedIndex < 0) return;
            var line = activeLine; int next = ReceivingUnitPicker.SelectedIndex;
            if (next == receivingUnitIndex) return;
            // Convert exactly when possible; never silently round a physical quantity.
            if (!string.IsNullOrWhiteSpace(QuantityBox.Text))
            {
                try
                {
                    decimal baseQty = ReadReceivedQuantity(line);
                    decimal converted = baseQty / ReceivingFactor(line, next);
                    if (converted * ReceivingFactor(line, next) != baseQty) throw new InvalidOperationException();
                    updatingEditor = true; QuantityBox.Text = Number(converted); updatingEditor = false;
                }
                catch
                {
                    updatingEditor = true; ReceivingUnitPicker.SelectedIndex = receivingUnitIndex; updatingEditor = false;
                    MessageText.Text = "Cannot convert this quantity exactly. Clear the received quantity before switching units."; return;
                }
            }
            receivingUnitIndex = next; SetItemInfo(line); MessageText.Text = ""; UpdatePreview();
        }
        private void SetItemInfo(ReceiptOrderLine line)
        {
            var item = line.OrderItem;
            decimal remaining = DraftRemaining(line);
            string baseUnit = item.BaseUnitSnapshot, buyUnit = item.PurchaseUnitSnapshot;
            // Distinguish actual confirmed stock from quantities allocated in this unsaved draft.
            if (line.Remaining == 0)
            {
                ItemInfo.Text = $"Completed — {item.ProductNameSnapshot}: all ordered quantity has already been received and confirmed. Remaining: 0 {baseUnit}.";
                ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
            }
            else if (remaining == 0)
            {
                ItemInfo.Text = $"Quantity complete — {item.ProductNameSnapshot}: the remaining order quantity is covered by this draft. Confirm the GRN to update stock.";
                ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
            }
            else
            {
                ItemInfo.Text = $"Still to accept: {remaining:0.###} {baseUnit}  |  1 {buyUnit} = {item.ConversionFactor:0.###} {baseUnit}";
                ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, remaining < 0 ? "DangerColor" : "TextColor");
            }
            string currentUnit = receivingUnitIndex == 0 ? buyUnit : baseUnit;
            QuantityLabel.Text = $"Delivered ({currentUnit}) *";
            RejectedLabel.Text = $"Rejected ({baseUnit})";
            CostLabel.Text = $"Cost / {buyUnit} (Rs.) *";
            UnitGuide.Text = receivingUnitIndex == 0 && item.ConversionFactor != 1m
                ? $"Counting in {buyUnit}: enter 1 for one {buyUnit}, not {item.ConversionFactor:0.###}. Rejected goods are counted in {baseUnit}."
                : $"Counting in {baseUnit}: enter the actual delivered amount in this unit. Rejected goods use the same unit.";
            FillRemainingButton.IsEnabled = editable && remaining > 0 && item.ConversionFactor > 0;
            CostHint.Text = $"Approved cost: Rs. {item.OrderPurchaseCost:N2} / {buyUnit}  |  Rejected quantity is always in {baseUnit}.";
            ExpiryLabel.Text = line.TracksExpiry ? "Expiry (dd/MM/yyyy) * if accepted" : "Expiry (dd/MM/yyyy, optional)";
        }
        private void FillRemaining_Click(object sender, RoutedEventArgs e)
        {
            if (!editable || activeLine is not ReceiptOrderLine line || DraftRemaining(line) <= 0 || line.OrderItem.ConversionFactor <= 0) return;
            // Explicit shortcut, not an automatic correction. Rejects and prices are unchanged.
            updatingEditor = true;
            receivingUnitIndex = DefaultReceivingIndex(line);
            ReceivingUnitPicker.SelectedIndex = receivingUnitIndex;
            QuantityBox.Text = Number(DraftRemaining(line) / ReceivingFactor(line, receivingUnitIndex));
            updatingEditor = false; editorDirty = true; MessageText.Text = "";
            UpdatePreview(); QuantityBox.Focus(); QuantityBox.SelectAll();
        }
        private void Header_Changed(object sender, TextChangedEventArgs e)
        {
            if (ready && !updatingEditor) MessageText.Text = "";
        }
        private void Editor_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready || updatingEditor) return; editorDirty = true; MessageText.Text = ""; UpdatePreview();
        }
        private GoodsReceivedItem ReadBatch(ReceiptOrderLine line)
        {
            var row = new GoodsReceivedItem
            {
                PurchaseOrderItemId = line.OrderItem.PurchaseOrderItemId,
                ReceivedQuantity = ReadReceivedQuantity(line),
                RejectedQuantity = ReadDecimal(RejectedBox.Text, "rejected quantity", true),
                ActualPurchaseCost = ReadDecimal(CostBox.Text, "actual purchase cost"),
                SupplierBatchNumber = BatchBox.Text.Trim(),
                ExpiryDate = ReadExpiryDate(),
                RejectionReason = RejectReasonBox.Text.Trim(),
                PriceChangeReason = PriceReasonBox.Text.Trim()
            };
            if (row.RejectedQuantity == 0) row.RejectionReason = null;
            if (row.AcceptedQuantity == 0 || row.ActualPurchaseCost == line.OrderItem.OrderPurchaseCost) row.PriceChangeReason = null;
            return row;
        }
        private static GoodsReceivedItem CopyBatch(GoodsReceivedItem row) => new()
        {
            PurchaseOrderItemId = row.PurchaseOrderItemId,
            ReceivedQuantity = row.ReceivedQuantity,
            RejectedQuantity = row.RejectedQuantity,
            ActualPurchaseCost = row.ActualPurchaseCost,
            SupplierBatchNumber = row.SupplierBatchNumber,
            ExpiryDate = row.ExpiryDate,
            RejectionReason = row.RejectionReason,
            PriceChangeReason = row.PriceChangeReason
        };
        private void ValidateCandidate(GoodsReceivedItem row)
        {
            DateTime date = ReadReceivedDate();
            if (date > DateTime.Today) throw new InvalidOperationException("Received date cannot be in the future.");
            var check = new GoodsReceivedNote { ReceivedDate = date };
            check.Items.AddRange(note.Items.Where(x => x != editing).Select(CopyBatch));
            check.Items.Add(row);
            GoodsReceivingRules.ValidateItems(check, lines, DateTime.Today, false);
        }
        private void ShowBatchMessage(string message, string color)
        {
            BatchPreview.Text = message;
            BatchPreview.SetResourceReference(TextBlock.ForegroundProperty, color);
        }
        private void UpdatePreview()
        {
            DeliveredPreview.Text = AcceptedPreview.Text = ValuePreview.Text = "—";
            AcceptedPreview.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
            ValuePreview.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
            RejectReasonPanel.Visibility = PriceReasonPanel.Visibility = Visibility.Collapsed;
            ApplyBatchButton.IsEnabled = false; BatchHint.Text = "";
            if (activeLine is not ReceiptOrderLine line)
            {
                if (editable && lines.Count > 0 && lines.All(x => DraftRemaining(x) == 0))
                {
                    bool confirmed = lines.All(x => x.Remaining == 0);
                    ItemInfo.Text = confirmed ? "All products have been fully received and confirmed." : "All remaining product quantities are covered by this draft. Review and confirm the GRN.";
                    ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                    ShowBatchMessage("No additional accepted quantity is needed. Select a product to record a rejected-only delivery, if required.", "SecondaryTextColor");
                }
                else
                {
                    ItemInfo.Text = "Select an order item to start.";
                    ItemInfo.SetResourceReference(TextBlock.ForegroundProperty, "TextColor");
                    ShowBatchMessage("Select a product to begin.", "SecondaryTextColor");
                }
                return;
            }
            SetItemInfo(line);
            var item = line.OrderItem;
            string baseUnit = item.BaseUnitSnapshot, buyUnit = item.PurchaseUnitSnapshot;
            try
            {
                if (item.ConversionFactor <= 0) throw new InvalidOperationException("Invalid purchase unit conversion. Ask the Manager to check the purchase order.");
                // Read each field separately so reason inputs appear even when other fields are invalid.
                bool validReject = decimal.TryParse(RejectedBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal rejectPreview);
                bool validCost = decimal.TryParse(CostBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal costPreview);
                RejectReasonPanel.Visibility = validReject && rejectPreview > 0 ? Visibility.Visible : Visibility.Collapsed;
                PriceReasonPanel.Visibility = validCost && costPreview != item.OrderPurchaseCost ? Visibility.Visible : Visibility.Collapsed;
                if (string.IsNullOrWhiteSpace(QuantityBox.Text))
                {
                    if (DraftRemaining(line) == 0)
                        ShowBatchMessage("No additional accepted quantity is allowed. If excess goods arrived, record them as fully rejected with a reason.", "SecondaryTextColor");
                    else
                        ShowBatchMessage("Enter the actual delivered quantity using the selected unit, or use the remaining-quantity shortcut.", "SecondaryTextColor");
                    return;
                }
                decimal received = ReadReceivedQuantity(line);
                DeliveredPreview.Text = $"{received:0.###} {baseUnit}";
                if (!PurchaseOrderCalculationService.IsValidPositiveQuantity(received)) throw new InvalidOperationException("Delivered quantity must be positive, within range and have at most 3 base-unit decimals.");
                decimal rejected = ReadDecimal(RejectedBox.Text, "rejected quantity", true);
                if (rejected < 0 || rejected > received || decimal.Round(rejected, 3) != rejected) throw new InvalidOperationException($"Rejected {baseUnit} must be between 0 and delivered {received:0.###}, with at most 3 decimals.");
                if (!item.BaseAllowsDecimal && (decimal.Truncate(received) != received || decimal.Truncate(rejected) != rejected)) throw new InvalidOperationException($"Enter whole {baseUnit}; this product does not support fractional base units.");
                decimal accepted = received - rejected, remaining = DraftRemaining(line);
                AcceptedPreview.Text = $"{accepted:0.###} {baseUnit}";
                PriceReasonPanel.Visibility = validCost && costPreview != item.OrderPurchaseCost && accepted > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (accepted > remaining)
                {
                    AcceptedPreview.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                    decimal allowed = remaining + rejected;
                    string example = receivingUnitIndex == 0 && item.ConversionFactor != 1m ? $" For one {buyUnit}, enter 1 (not {item.ConversionFactor:0.###})." : "";
                    BatchHint.Text = $"With the current rejected quantity, delivered quantity can be at most {allowed:0.###} {baseUnit}. Check actual delivery or arrange a separate approved PO for excess accepted goods.";
                    ShowBatchMessage($"Too many goods to accept: {accepted:0.###} {baseUnit}, but only {remaining:0.###} {baseUnit} remain.{example}", "DangerColor"); return;
                }
                decimal cost = ReadDecimal(CostBox.Text, "actual purchase cost");
                if (!PurchaseOrderCalculationService.IsValidPurchaseCost(cost) || cost <= 0) throw new InvalidOperationException($"Enter a positive cost per {buyUnit} with at most 2 decimals.");
                decimal total = decimal.Round(accepted * cost / item.ConversionFactor, 2, MidpointRounding.AwayFromZero);
                ValuePreview.Text = total.ToString("N2");
                BatchHint.Text = $"Remaining after this batch: {remaining - accepted:0.###} {baseUnit}  |  Cost / {baseUnit}: Rs. {cost / item.ConversionFactor:0.######}  |  Price difference / {buyUnit}: Rs. {cost - item.OrderPurchaseCost:N2}";
                var row = ReadBatch(line); ValidateCandidate(row);
                ShowBatchMessage(editing == null ? "Ready to add this batch. Stock changes only after confirmation." : "Ready to update this draft batch.", "SuccessColor");
                ApplyBatchButton.IsEnabled = editable;
            }
            catch (OverflowException) { ShowBatchMessage("Quantity or value is too large. Check the selected unit and cost.", "DangerColor"); }
            catch (InvalidOperationException ex) { ShowBatchMessage(ex.Message, "DangerColor"); }
            catch (ArgumentException ex) { ShowBatchMessage(ex.Message, "DangerColor"); }
        }
        private void ClearBatch_Click(object sender, RoutedEventArgs e)
        {
            if ((editorDirty || editing != null) && MessageBox.Show(this, "Clear the current batch fields? Already added batches are kept.", "Clear batch", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ResetEditor(); MessageText.Text = "";
        }
        private void ApplyBatch_Click(object sender, RoutedEventArgs e)
        {
            if (!editable) return;
            try
            {
                if (activeLine is not ReceiptOrderLine line) throw new InvalidOperationException("Select a purchase order item.");
                var row = ReadBatch(line); ValidateCandidate(row);
                if (editing != null) note.Items[note.Items.IndexOf(editing)] = row; else note.Items.Add(row);
                ResetEditor(); RefreshBatches(); MessageText.Text = "";
            }
            catch (Exception ex) { MessageText.Text = ex.Message; ShowBatchMessage(ex.Message, "DangerColor"); }
        }
        private void EditBatch_Click(object sender, RoutedEventArgs e)
        {
            if (BatchesTable.SelectedItem is not GoodsReceivedItem row) { MessageText.Text = "Select a batch to edit."; return; }
            if ((editorDirty || editing != null) && MessageBox.Show(this, "Discard the un-applied batch changes?", "Edit batch", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            editing = row; updatingEditor = true;
            activeLine = lines.FirstOrDefault(x => x.OrderItem.PurchaseOrderItemId == row.PurchaseOrderItemId);
            ItemPicker.SelectedItem = activeLine; OrderLinesTable.SelectedItem = activeLine; ConfigureItem(activeLine, activeLine == null ? 0 : DefaultReceivingIndex(activeLine));
            ItemPicker.IsEnabled = false; // Keep the original product fixed while editing its batch.
            QuantityBox.Text = Number(activeLine == null ? row.ReceivedQuantity : row.ReceivedQuantity / ReceivingFactor(activeLine, receivingUnitIndex)); RejectedBox.Text = Number(row.RejectedQuantity); CostBox.Text = Number(row.ActualPurchaseCost);
            BatchBox.Text = row.SupplierBatchNumber ?? ""; ExpiryBox.SelectedDate = row.ExpiryDate; invalidExpiryDate = false;
            RejectReasonBox.Text = row.RejectionReason ?? ""; PriceReasonBox.Text = row.PriceChangeReason ?? "";
            if (ItemPicker.SelectedItem is ReceiptOrderLine l) SetItemInfo(l);
            ApplyBatchButton.Content = "Update batch"; editorDirty = false; updatingEditor = false; UpdatePreview(); EditorPanel.BringIntoView();
        }
        private void RemoveBatch_Click(object sender, RoutedEventArgs e)
        {
            if (BatchesTable.SelectedItem is not GoodsReceivedItem row) { MessageText.Text = "Select a batch to remove."; return; }
            if (MessageBox.Show(this, "Remove this draft batch?", "Remove batch", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            note.Items.Remove(row); if (editing == row) ResetEditor(); RefreshBatches();
            if (ItemPicker.SelectedItem is ReceiptOrderLine l) SetItemInfo(l); UpdatePreview(); MessageText.Text = "";
        }
        // Display only: rejected goods are never added to receipt value or stock.
        private string RejectedValueEstimate()
        {
            try
            {
                decimal total = 0;
                foreach (var row in note.Items.Where(x => x.RejectedQuantity > 0))
                {
                    if (row.ConversionFactor <= 0 || row.ActualPurchaseCost <= 0) return "Unavailable";
                    total += decimal.Round(row.RejectedQuantity * row.ActualPurchaseCost / row.ConversionFactor, 2, MidpointRounding.AwayFromZero);
                }
                return total.ToString("N2");
            }
            catch (OverflowException) { return "Unavailable"; }
        }
        private void RefreshBatches()
        {
            BatchesTable.ItemsSource = null; BatchesTable.ItemsSource = note.Items.ToList();
            BatchCountText.Text = note.Items.Count.ToString(); RejectedCountText.Text = note.Items.Count(x => x.RejectedQuantity > 0).ToString(); TotalText.Text = note.Items.Sum(x => x.LineTotal).ToString("N2");
            RejectedValueText.Text = RejectedValueEstimate();
            // Never add quantities of different products or different base units together.
            var productSummary = note.Items.GroupBy(x => new { x.ProductId, x.ProductName, x.BaseUnit })
                .Select(g => new
                {
                    g.Key.ProductName,
                    g.Key.BaseUnit,
                    Delivered = g.Sum(x => x.ReceivedQuantity),
                    Rejected = g.Sum(x => x.RejectedQuantity),
                    Accepted = g.Sum(x => x.AcceptedQuantity),
                    AcceptedValue = g.Sum(x => x.LineTotal)
                }).OrderBy(x => x.ProductName).ThenBy(x => x.BaseUnit).ToList();
            ProductSummaryTable.ItemsSource = productSummary;
            ProductSummaryTable.Visibility = productSummary.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptySummaryText.Visibility = productSummary.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FooterTotal.Text = $"{note.Items.Count} batch(es) added  •  Accepted total: Rs. {note.Items.Sum(x => x.LineTotal):N2}";
            bool variance = GoodsReceivingRules.HasVariance(note.Items); AcceptVarianceBox.IsChecked = false;
            AcceptVarianceBox.Visibility = editable && variance && user.Role == "Manager" ? Visibility.Visible : Visibility.Collapsed;
            bool hasAccepted = note.Items.Any(x => x.AcceptedQuantity > 0);
            VarianceText.Text = variance ? (editable && user.Role != "Manager" ? "Actual purchase price differs from the approved PO. Save draft for Manager review." : "Actual purchase price differs from the approved PO. Review the approved and actual cost columns.") : hasAccepted ? "Purchase price unchanged for accepted goods." : "No accepted goods to compare with the approved purchase price.";
            ConfirmButton.IsEnabled = editable && (!variance || user.Role == "Manager");
            VarianceText.SetResourceReference(TextBlock.ForegroundProperty, variance ? "WarningColor" : hasAccepted ? "SuccessColor" : "SecondaryTextColor");
            StockNotice.Text = note.Status == "Completed" ? "Completed receipt: accepted goods recorded in stock; no further edits allowed." : note.Status == "Cancelled" ? "Cancelled draft: no stock was added." : "Drafts do not affect stock. Confirmation permanently records accepted batches and updates the purchase order. Rejected goods never enter stock.";
        }
        private async void Save_Click(object sender, RoutedEventArgs e) => await Save(false);
        private async void Confirm_Click(object sender, RoutedEventArgs e) => await Save(true);
        private async Task Save(bool confirm)
        {
            if (!editable || busy) return;
            try
            {
                if (editorDirty || editing != null) { EditorPanel.BringIntoView(); throw new InvalidOperationException("Add, update or clear the current batch before saving. Unapplied fields are not included."); }
                note.DeliveryReference = ReferenceBox.Text; note.InvoiceNumber = InvoiceBox.Text; note.Notes = NotesBox.Text;
                if (invalidReceivedDate || !ReceivedDateBox.SelectedDate.HasValue) { ReceivedDateBox.BringIntoView(); ReceivedDateBox.Focus(); }
                note.ReceivedDate = ReadReceivedDate();
                if (string.IsNullOrWhiteSpace(note.DeliveryReference)) { ReferenceBox.BringIntoView(); ReferenceBox.Focus(); throw new InvalidOperationException("Enter the supplier delivery note number."); }
                if (note.ReceivedDate > DateTime.Today) { ReceivedDateBox.BringIntoView(); throw new InvalidOperationException("Received date cannot be in the future."); }
                if (note.Items.Count == 0) { EditorPanel.BringIntoView(); throw new InvalidOperationException("Add at least one received batch before saving."); }
                GoodsReceivingRules.ValidateItems(note, lines, DateTime.Today, confirm);
                bool accept = AcceptVarianceBox.IsChecked == true;
                if (confirm)
                {
                    if (GoodsReceivingRules.HasVariance(note.Items) && user.Role == "Manager" && !accept)
                        AcceptVarianceBox.BringIntoView();
                    GoodsReceivingRules.RequireConfirmationRole(user.Role, note, accept);
                    string quantities = string.Join("\n", note.Items.GroupBy(x => new { x.ProductId, x.ProductName, x.BaseUnit }).Select(g => $"{g.Key.ProductName}: accept {g.Sum(x => x.AcceptedQuantity):0.###} {g.Key.BaseUnit}, reject {g.Sum(x => x.RejectedQuantity):0.###} {g.Key.BaseUnit}"));
                    if (MessageBox.Show(this, $"Confirm this receipt?\n\n{quantities}\n\nAccepted value: Rs. {note.Items.Sum(x => x.LineTotal):N2}\nOnly accepted goods enter stock. Completed GRNs cannot be edited.", "Confirm goods receipt", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                }
                busy = true; DialogRoot.IsEnabled = false; MessageText.Text = "Saving...";
                var result = await Task.Run(() => service.Save(user, note, confirm, accept));
                saved = true; busy = false; MessageBox.Show(this, $"{result.GrnNumber} — {result.Status}", "Goods received note", MessageBoxButton.OK, MessageBoxImage.Information); DialogResult = true;
            }
            catch (Exception ex) { MessageText.Text = ex.Message; }
            finally { busy = false; DialogRoot.IsEnabled = true; }
        }
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (busy) { e.Cancel = true; return; }
            if (editable && !saved && MessageBox.Show(this, "Close without saving any unsaved changes?", "Goods received note", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) e.Cancel = true;
        }
    }
}
