using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;

namespace SmartMart360.UI.Views.Business.Purchasing
{
    public partial class SupplierPaymentsPage : UserControl
    {
        private readonly User user;
        private readonly SupplierPaymentService service = new();
        private SupplierPaymentSnapshot snapshot = new();
        private bool ready, busy, loaded, hasSnapshot, fillingReceipt;
        public SupplierPaymentsPage(User currentUser)
        {
            user = currentUser; InitializeComponent();
            StatusFilter.ItemsSource = new[] { "All invoices", "Unpaid", "Partially paid", "Paid", "Overdue" }; StatusFilter.SelectedIndex = 0;
            MethodPicker.ItemsSource = new[] { "Cash", "Bank Transfer", "Cheque", "Card" }; MethodPicker.SelectedIndex = 0;
            InvoiceDatePicker.SelectedDate = null; PaymentDatePicker.SelectedDate = DateTime.Today;
            HistoryFilter.ItemsSource = new[] { "Selected invoice", "All payments" }; HistoryFilter.SelectedIndex = 0;
            ready = true;
        }
        private static string Money(decimal n) => n.ToString("N2", CultureInfo.CurrentCulture);
        private static decimal ReadMoney(string value)
        {
            if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out decimal result))
                throw new InvalidOperationException("Enter the amount without thousands separators.");
            SupplierPaymentRules.CheckMoney(result); return result;
        }
        private void Error(Exception ex)
        {
            ResultText.Text = ex.Message;
            MessageBox.Show(ex.Message, "Supplier payments", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        private async void Page_Loaded(object sender, RoutedEventArgs e)
        { if (loaded) return; loaded = true; await RefreshAsync(); }
        private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();
        private void Busy(bool value)
        {
            busy = value;
            EditorRoot.IsEnabled = !value && hasSnapshot;
        }
        private void OpenPayment_Click(object sender, RoutedEventArgs e)
        {
            if (!busy && hasSnapshot && InvoiceGrid.SelectedItem is SupplierInvoice)
                PaymentSection.BringIntoView();
        }
        // Each grid keeps its own scrollbar. A wheel movement at either end
        // continues scrolling the page instead of getting trapped in the grid.
        private void Table_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is not DataGrid grid || e.Delta == 0) return;
            var inner = grid.Template?.FindName("DG_ScrollViewer", grid) as ScrollViewer
                      ?? FindScrollViewer(grid);
            bool pageOnly = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool canScrollInside = inner != null && (e.Delta > 0
                ? inner.VerticalOffset > 0.5
                : inner.VerticalOffset < inner.ScrollableHeight - 0.5);
            if (!pageOnly && canScrollInside)
            {
                // Use the table's normal WPF wheel behavior (including virtualization).
                return;
            }
            e.Handled = true;
            PageScrollViewer.ScrollToVerticalOffset(Math.Max(0,
                Math.Min(PageScrollViewer.ScrollableHeight, PageScrollViewer.VerticalOffset - e.Delta)));
        }
        private static ScrollViewer? FindScrollViewer(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ScrollViewer viewer) return viewer;
                var nested = FindScrollViewer(child);
                if (nested != null) return nested;
            }
            return null;
        }
        private void InvoiceInput_Changed(object sender, RoutedEventArgs e)
        { if (ready && !fillingReceipt) UpdateReceipts(); }
        private void PaymentInput_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            if (ReferenceEquals(sender, MethodPicker))
            {
                // A reference for another payment method must not be reused.
                PaymentReferenceBox.Clear();
                PreparePaymentReference();
            }
            UpdatePaymentEntry();
        }
        private void PreparePaymentReference()
        {
            bool cash = string.Equals(MethodPicker.SelectedItem as string, "Cash", StringComparison.Ordinal);
            PaymentReferenceBox.IsReadOnly = cash;
            PaymentReferenceBox.ToolTip = cash
                ? "Automatically generated internal cash reference."
                : "Enter the actual bank, cheque or card transaction reference.";
            if (!cash) return;
            if (InvoiceGrid.SelectedItem is SupplierInvoice invoice && invoice.Outstanding > 0)
            {
                // Generate once per payment entry, not on each amount/date change.
                // The database still enforces unique references per invoice.
                if (string.IsNullOrWhiteSpace(PaymentReferenceBox.Text))
                    PaymentReferenceBox.Text = $"CASH-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N").Substring(0, 16).ToUpperInvariant()}";
            }
            else if (PaymentReferenceBox.Text.Length > 0)
                PaymentReferenceBox.Clear();
        }
        private async Task LoadAsync()
        {
            int? selectedId = (InvoiceGrid.SelectedItem as SupplierInvoice)?.InvoiceId;
            hasSnapshot = false;
            snapshot = await Task.Run(() => service.Load(user));
            ReceiptGrid.ItemsSource = snapshot.Receipts;
            ReceiptGrid.UnselectAll();
            ReceiptCountText.Text = $"{snapshot.Receipts.Count} pending GRN(s) · Rs. {Money(snapshot.Receipts.Sum(r => r.AcceptedTotal))}";
            ReceiptEmptyText.Visibility = snapshot.Receipts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter();
            if (selectedId.HasValue)
                InvoiceGrid.SelectedItem = InvoiceGrid.Items.Cast<SupplierInvoice>().FirstOrDefault(i => i.InvoiceId == selectedId.Value);
            InvoiceTotalText.Text = Money(snapshot.Invoices.Sum(i => i.InvoiceTotal));
            PaidText.Text = Money(snapshot.Invoices.Sum(i => i.PaidTotal));
            BalanceText.Text = Money(snapshot.Invoices.Sum(i => i.Outstanding));
            OverdueText.Text = Money(snapshot.Invoices.Where(i => i.IsOverdue).Sum(i => i.Outstanding));
            UpdateReceipts(); UpdateInvoice(); hasSnapshot = true;
        }
        private async Task RefreshAsync()
        {
            if (busy) return; Busy(true); ResultText.Text = "Refreshing supplier payment records…";
            try { await LoadAsync(); ResultText.Text = "Updated. Search by invoice number, supplier or GRN."; }
            catch (Exception ex) { Error(ex); }
            finally { Busy(false); }
        }
        private BillableReceipt[] SelectedReceipts() => ReceiptGrid.SelectedItems.Cast<BillableReceipt>().ToArray();
        private void Receipt_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || fillingReceipt) return;
            fillingReceipt = true;
            try
            {
                var rows = SelectedReceipts();
                // A known supplier invoice can cover several completed receipts.
                // Select all currently unbilled receipts with that supplier/reference.
                // Do not guess a group when the reference is missing.
                if (rows.Length == 1 && !string.IsNullOrWhiteSpace(rows[0].InvoiceReference))
                {
                    var first = rows[0];
                    foreach (var receipt in snapshot.Receipts)
                    {
                        if (receipt.SupplierId == first.SupplierId &&
                           string.Equals(receipt.InvoiceReference.Trim(), first.InvoiceReference.Trim(), StringComparison.OrdinalIgnoreCase) &&
                           !ReceiptGrid.SelectedItems.Contains(receipt))
                            ReceiptGrid.SelectedItems.Add(receipt);
                    }
                    rows = SelectedReceipts();
                }
                var refs = rows.Select(r => (r.InvoiceReference ?? "").Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                InvoiceReferenceBox.Text = refs.Length == 1 ? refs[0] : "";
                InvoiceReferenceBox.IsReadOnly = refs.Length == 1;
                InvoiceAmountBox.Text = rows.Length == 0 ? "" : rows.Sum(r => r.AcceptedTotal).ToString("0.00", CultureInfo.CurrentCulture);
                // Received date is a convenience default, not evidence of the actual invoice date.
                // For several receipts use the earliest received date; the manager may correct it.
                InvoiceDatePicker.SelectedDate = rows.Length == 0
                    ? (DateTime?)null
                    : rows.Min(r => r.ReceivedDate.Date);
            }
            finally { fillingReceipt = false; }
            UpdateReceipts();
        }
        private void UpdateReceipts()
        {
            var rows = SelectedReceipts();
            RegisterButton.IsEnabled = false;
            ExpectedAmountText.Text = rows.Length == 0 ? "—" : Money(rows.Sum(r => r.AcceptedTotal));
            InvoiceValidationText.Text = "";
            if (rows.Length == 0)
            {
                ReceiptHint.Text = snapshot.Receipts.Count == 0 ? "No unbilled completed GRNs with accepted value." : "Select at least one completed GRN.";
                return;
            }
            if (rows.Any(r => r.SupplierId != rows[0].SupplierId || r.CreditDays != rows[0].CreditDays))
            { ReceiptHint.Text = "Select one supplier with matching credit days."; return; }
            var refs = rows.Select(r => (r.InvoiceReference ?? "").Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (refs.Length > 1) { ReceiptHint.Text = "Selected GRNs contain different invoice references."; return; }
            ReceiptHint.Text = $"{rows.Length} selected · {rows[0].SupplierName} · {rows[0].CreditDays} credit days";
            if (string.IsNullOrWhiteSpace(InvoiceReferenceBox.Text))
            { InvoiceValidationText.Text = "Enter the supplier invoice number (not recorded on the GRN)."; return; }
            string reference = InvoiceReferenceBox.Text.Trim();
            if (snapshot.Receipts.Any(r => r.SupplierId == rows[0].SupplierId &&
                string.Equals(r.InvoiceReference.Trim(), reference, StringComparison.OrdinalIgnoreCase) &&
                !rows.Any(selected => selected.GrnId == r.GrnId)))
            { InvoiceValidationText.Text = "Include every pending GRN for this supplier invoice."; return; }
            if (!InvoiceDatePicker.SelectedDate.HasValue)
            { InvoiceValidationText.Text = "Choose the actual date printed on the supplier invoice."; return; }
            if (string.IsNullOrWhiteSpace(InvoiceAmountBox.Text))
            { InvoiceValidationText.Text = "Check the invoice amount against the supplier document."; return; }
            try
            {
                var due = SupplierPaymentRules.ValidateInvoice(rows, InvoiceReferenceBox.Text, InvoiceDatePicker.SelectedDate.Value, ReadMoney(InvoiceAmountBox.Text), DateTime.Today);
                InvoiceValidationText.Text = $"Ready to verify · Due {due:yyyy-MM-dd}. Check the original invoice date and amount.";
                RegisterButton.IsEnabled = true;
            }
            catch (InvalidOperationException ex) { InvoiceValidationText.Text = ex.Message; }
        }
        private void Filter_Changed(object sender, RoutedEventArgs e) { if (ready) ApplyFilter(); }
        private void ApplyFilter()
        {
            string query = SearchBox.Text.Trim(); string status = StatusFilter.SelectedItem as string ?? "All invoices";
            int? selectedId = (InvoiceGrid.SelectedItem as SupplierInvoice)?.InvoiceId;
            var filtered = snapshot.Invoices.Where(i => (status == "All invoices" || (status == "Overdue" ? i.IsOverdue : i.Status == status)) &&
                (i.InvoiceNumber.Contains(query, StringComparison.OrdinalIgnoreCase) || i.SupplierName.Contains(query, StringComparison.OrdinalIgnoreCase) || i.GrnNumbers.Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
            InvoiceGrid.ItemsSource = filtered;
            if (selectedId.HasValue) InvoiceGrid.SelectedItem = filtered.FirstOrDefault(i => i.InvoiceId == selectedId.Value);
            InvoiceCountText.Text = $"{filtered.Count} of {snapshot.Invoices.Count} invoices";
            InvoiceEmptyText.Text = snapshot.Invoices.Count == 0 ? "No verified invoices yet. Select a pending GRN above to verify its invoice." : "No invoices match the selected filters.";
            InvoiceEmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateInvoice();
        }
        private void Invoice_Changed(object sender, SelectionChangedEventArgs e) { if (ready) { PaymentAmountBox.Clear(); PaymentReferenceBox.Clear(); UpdateInvoice(); } }
        private void UpdateInvoice()
        {
            var i = InvoiceGrid.SelectedItem as SupplierInvoice;
            OpenPaymentButton.IsEnabled = i != null;
            UpdatePaymentHistory();
            InvoiceSelectionText.Text = i == null ? "No invoice selected" : $"{i.InvoiceNumber} · {i.SupplierName}";
            InvoiceHint.Text = i == null ? "Select an invoice to view its details and payments." : $"Outstanding: Rs. {Money(i.Outstanding)} · Due: {i.DueDate:yyyy-MM-dd} · {i.Status}";
            PaymentTitleText.Text = i == null ? "No invoice selected" : $"{i.InvoiceNumber} · {i.SupplierName}";
            PaymentBalanceText.Text = i == null ? "—" : Money(i.Outstanding);
            PaymentHint.Text = i == null ? "Choose an invoice above." : $"Invoice: Rs. {Money(i.InvoiceTotal)} · Paid: Rs. {Money(i.PaidTotal)} · Invoice date: {i.InvoiceDate:yyyy-MM-dd} · Due: {i.DueDate:yyyy-MM-dd} · {i.CreditDays} credit days · GRNs: {i.GrnNumbers}";
            PreparePaymentReference();
            UpdatePaymentEntry();
        }
        // History scope changes only the read-only list, never the payment target or entry fields.
        private void HistoryFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ready) UpdatePaymentHistory();
        }
        private void UpdatePaymentHistory()
        {
            bool all = HistoryFilter.SelectedIndex == 1;
            var selected = InvoiceGrid.SelectedItem as SupplierInvoice;
            var invoiceLookup = snapshot.Invoices.ToDictionary(i => i.InvoiceId);
            var payments = snapshot.Payments
                .Where(p => all || (selected != null && p.InvoiceId == selected.InvoiceId))
                .Select(p =>
                {
                    invoiceLookup.TryGetValue(p.InvoiceId, out var invoice);
                    return new
                    {
                        InvoiceLabel = invoice == null ? $"Invoice ID {p.InvoiceId}" : $"{invoice.InvoiceNumber} · {invoice.SupplierName}",
                        p.Reference,
                        p.PaymentDate,
                        p.Method,
                        p.Amount,
                        p.RecordedBy
                    };
                }).ToList();
            HistoryInvoiceColumn.Visibility = all ? Visibility.Visible : Visibility.Collapsed;
            PaymentGrid.ItemsSource = payments;
            PaymentCountText.Text = $"{payments.Count} payment(s)";
            HistoryTotalText.Text = $"Total: Rs. {Money(payments.Sum(p => p.Amount))}";
            PaymentEmptyText.Text = all ? "No supplier payments have been recorded." :
                selected == null ? "Select an invoice above, or choose All payments." : "No payments have been recorded for this invoice.";
            PaymentEmptyText.Visibility = payments.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        private void UpdatePaymentEntry()
        {
            var i = InvoiceGrid.SelectedItem as SupplierInvoice;
            bool canPay = i != null && i.Outstanding > 0;
            PaymentFields.IsEnabled = FullButton.IsEnabled = canPay;
            PayButton.IsEnabled = false;
            if (!canPay) { PaymentValidationText.Text = i == null ? "Select an invoice first." : "Invoice fully settled."; return; }
            if (string.IsNullOrWhiteSpace(PaymentAmountBox.Text) || string.IsNullOrWhiteSpace(PaymentReferenceBox.Text) || !PaymentDatePicker.SelectedDate.HasValue)
            { PaymentValidationText.Text = "Enter the actual payment details."; return; }
            try
            {
                decimal amount = ReadMoney(PaymentAmountBox.Text);
                SupplierPaymentRules.ValidatePayment(i!, amount, PaymentReferenceBox.Text, MethodPicker.SelectedItem as string ?? "", PaymentDatePicker.SelectedDate.Value, DateTime.Today);
                PaymentValidationText.Text = $"Remaining after payment: Rs. {Money(i!.Outstanding - amount)}";
                PayButton.IsEnabled = true;
            }
            catch (InvalidOperationException ex) { PaymentValidationText.Text = ex.Message; }
        }
        private void Full_Click(object sender, RoutedEventArgs e)
        { if (InvoiceGrid.SelectedItem is SupplierInvoice i) PaymentAmountBox.Text = i.Outstanding.ToString("0.00", CultureInfo.CurrentCulture); }
        private async void Register_Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            try
            {
                var receipts = SelectedReceipts(); string reference = SupplierPaymentRules.Reference(InvoiceReferenceBox.Text);
                DateTime date = InvoiceDatePicker.SelectedDate ?? throw new InvalidOperationException("Select invoice date.");
                decimal total = ReadMoney(InvoiceAmountBox.Text);
                DateTime due = SupplierPaymentRules.ValidateInvoice(receipts, reference, date, total, DateTime.Today);
                if (MessageBox.Show($"Register {reference} for {receipts[0].SupplierName}?\n{receipts.Length} GRN(s)\nInvoice total: Rs. {Money(total)}\nDue: {due:yyyy-MM-dd}\n\nConfirm the original supplier invoice number, date and amount match these receipts, and all its deliveries have been received. This creates an outstanding payable.", "Verify invoice", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                Busy(true);
                await Task.Run(() => service.RegisterInvoice(user, receipts.Select(r => r.GrnId).ToArray(), reference, date, total));
                ReceiptGrid.UnselectAll(); InvoiceReferenceBox.Clear(); InvoiceAmountBox.Clear(); InvoiceDatePicker.SelectedDate = null;
                try
                {
                    await LoadAsync();
                    SearchBox.Clear(); StatusFilter.SelectedIndex = 0;
                    InvoiceGrid.SelectedItem = snapshot.Invoices.FirstOrDefault(i => i.InvoiceNumber.Equals(reference, StringComparison.OrdinalIgnoreCase) && i.GrnNumbers.Contains(receipts[0].GrnNumber, StringComparison.OrdinalIgnoreCase));
                    ResultText.Text = "Invoice verified successfully. Record a full or partial payment when made.";
                    if (InvoiceGrid.SelectedItem is SupplierInvoice) PaymentSection.BringIntoView();
                }
                catch (Exception ex) { hasSnapshot = false; ResultText.Text = "Invoice registered. Refresh before any further entry. " + ex.Message; MessageBox.Show(ResultText.Text); }
            }
            catch (Exception ex) { Error(ex); }
            finally { Busy(false); }
        }
        private async void Pay_Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            try
            {
                if (InvoiceGrid.SelectedItem is not SupplierInvoice i) throw new InvalidOperationException("Select an invoice.");
                decimal amount = ReadMoney(PaymentAmountBox.Text); string reference = SupplierPaymentRules.Reference(PaymentReferenceBox.Text);
                string method = MethodPicker.SelectedItem as string ?? ""; DateTime date = PaymentDatePicker.SelectedDate ?? throw new InvalidOperationException("Select payment date.");
                SupplierPaymentRules.ValidatePayment(i, amount, reference, method, date, DateTime.Today);
                if (MessageBox.Show($"Record payment of Rs. {Money(amount)} for {i.InvoiceNumber}?\nMethod: {method}\nReference: {reference}\nExpected remaining: Rs. {Money(i.Outstanding - amount)}\n\nConfirm the actual payment has already occurred.", "Verify payment", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                Busy(true); await Task.Run(() => service.RecordPayment(user, i.InvoiceId, amount, reference, method, date));
                PaymentAmountBox.Clear(); PaymentReferenceBox.Clear();
                try
                {
                    await LoadAsync();
                    var refreshed = snapshot.Invoices.FirstOrDefault(x => x.InvoiceId == i.InvoiceId);
                    if (refreshed != null)
                    {
                        // Keep the paid invoice visible even if the old status filter excludes it.
                        if (!InvoiceGrid.Items.Contains(refreshed)) { SearchBox.Clear(); StatusFilter.SelectedIndex = 0; }
                        InvoiceGrid.SelectedItem = refreshed;
                    }
                    ResultText.Text = "Payment recorded successfully.";
                }
                catch (Exception ex) { hasSnapshot = false; ResultText.Text = "Payment recorded. Refresh before any further entry. " + ex.Message; MessageBox.Show(ResultText.Text); }
            }
            catch (Exception ex) { Error(ex); }
            finally { Busy(false); }
        }
    }
}
