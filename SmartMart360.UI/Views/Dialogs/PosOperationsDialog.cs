using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Sales;
using SmartMart360.Core.Services.Business.Sales;
using System.Windows.Media;
using SmartMart360.Data.Services.Business.Sales;
namespace SmartMart360.UI.Views.Dialogs
{
    // Modal dialogs share theme resources and retain inputs if validation fails.
    public static class PosOperationsDialog
    {
        private static Window Create(Window? owner, string title, out StackPanel body, double width = 520)
        {
            var w = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 32, MinWidth = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.CanResize };
            if (owner != null) w.Owner = owner; else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.SetResourceReference(Window.BackgroundProperty, "BackgroundColor"); w.SetResourceReference(Window.ForegroundProperty, "TextColor");
            body = new StackPanel { Margin = new Thickness(22) }; w.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var heading = Text(body, title); heading.FontSize = 24; heading.FontWeight = FontWeights.SemiBold; return w;
        }
        private static TextBlock Text(Panel panel, string text)
        { var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 7) }; t.SetResourceReference(TextBlock.ForegroundProperty, "TextColor"); panel.Children.Add(t); return t; }
        private static TextBox Field(Panel panel, string label, string value = "", int max = 500)
        { Text(panel, label); var b = new TextBox { Text = value, MaxLength = max, MinHeight = 36, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8) }; b.SetResourceReference(Control.BackgroundProperty, "InputColor"); b.SetResourceReference(Control.ForegroundProperty, "TextColor"); b.SetResourceReference(TextBox.CaretBrushProperty, "TextColor"); b.SetResourceReference(Control.BorderBrushProperty, "BorderColor"); panel.Children.Add(b); return b; }
        private static Button Button(Panel panel, string label, Action action, bool primary = false)
        { var b = new Button { Content = label, Margin = new Thickness(0, 5, 8, 0), Padding = new Thickness(12, 8, 12, 8), MinHeight = 36 }; b.SetResourceReference(FrameworkElement.StyleProperty, primary ? "PrimaryButtonStyle" : "SecondaryButtonStyle"); b.Click += (_, __) => action(); panel.Children.Add(b); return b; }
        private static decimal Read(string raw) { if (!decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var n)) throw new ArgumentException("Enter a valid number."); return n; }
        private static void Guard(Window w, Action a) { try { a(); } catch (Exception e) { MessageBox.Show(w, e.Message, "POS", MessageBoxButton.OK, MessageBoxImage.Warning); } }
        private static DataGrid Grid(Panel p, params (string Header, string Path, string Format)[] cols)
        {
            var g = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single, Height = 230, Margin = new Thickness(0, 4, 0, 8) };
            g.SetResourceReference(Control.BackgroundProperty, "CardColor"); g.SetResourceReference(Control.ForegroundProperty, "TextColor"); g.SetResourceReference(DataGrid.RowBackgroundProperty, "CardColor"); g.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "BackgroundColor"); g.SetResourceReference(Control.BorderBrushProperty, "BorderColor");
            var hs = new Style(typeof(DataGridColumnHeader)); hs.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("CardColor"))); hs.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("TextColor"))); g.ColumnHeaderStyle = hs;
            foreach (var c in cols) { var b = new Binding(c.Path); if (c.Format.Length > 0) b.StringFormat = c.Format; g.Columns.Add(new DataGridTextColumn { Header = c.Header, Binding = b, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }); }
            p.Children.Add(g); return g;
        }
        public static string? Ask(Window? owner, string title, string label, string value)
        { var w = Create(owner, title, out var body); var field = Field(body, label, value); string? result = null; var actions = new WrapPanel(); body.Children.Add(actions); Button(actions, "Apply", () => { result = field.Text; w.DialogResult = true; }, true).IsDefault = true; Button(actions, "Cancel", () => w.Close()).IsCancel = true; w.Loaded += (_, __) => { field.Focus(); field.SelectAll(); }; w.ShowDialog(); return result; }
        public static HeldBill? PickHeld(Window? owner, User user, PosService service)
        {
            var w = Create(owner, "Recall a held bill", out var body, 760); Text(body, "Your unpaid saved bills. Stock is not reserved; current prices and stock are verified at checkout.");
            var g = Grid(body, ("Label", "Label", ""), ("Last updated", "Updated", "yyyy-MM-dd HH:mm"), ("Total LKR", "Total", "N2"), ("Bill number", "Number", "")); g.ItemsSource = service.Held(user); HeldBill? selected = null; var actions = new WrapPanel(); body.Children.Add(actions);
            Button(actions, "Recall selected", () => Guard(w, () => { selected = g.SelectedItem as HeldBill ?? throw new ArgumentException("Select a held bill."); w.DialogResult = true; }), true);
            Button(actions, "Cancel held bill", () => Guard(w, () => { var h = g.SelectedItem as HeldBill ?? throw new ArgumentException("Select a held bill."); if (MessageBox.Show(w, "Cancel saved bill permanently? No stock is affected.", "Cancel hold", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return; service.CancelHold(user, h); g.ItemsSource = service.Held(user); })); Button(actions, "Close", () => w.Close()).IsCancel = true; w.ShowDialog(); return selected;
        }
        private static Border CashCard(Panel panel, out StackPanel inner)
        {
            inner = new StackPanel(); var card = new Border { Child = inner, CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Margin = new Thickness(0, 4, 0, 8), BorderThickness = new Thickness(1) };
            card.SetResourceReference(Border.BackgroundProperty, "CardColor"); card.SetResourceReference(Border.BorderBrushProperty, "BorderColor"); panel.Children.Add(card); return card;
        }
        public static void ShowShift(Window? owner, User user, PosService service)
        {
            var shift = service.CurrentShift(user); var w = Create(owner, shift == null ? "Cashier shift control" : shift.PendingReview ? "Count submitted" : "Blind cash reconciliation", out var body, 840);
            if (user.Role == "Manager") Button(body, "Manager · review submitted counts / audit history", () => Guard(w, () => { ShowShiftReview(w, user, service); w.DialogResult = true; }));
            if (shift == null) { Text(body, "Count the physical opening float before starting checkout."); var opening = Field(body, "Opening cash (LKR)", ""); Text(body, "Enter the actual opening amount. If no cash is present, explicitly enter 0."); var start = Button(body, "Open shift & unlock POS", () => Guard(w, () => { service.OpenShift(user, Read(opening.Text)); w.DialogResult = true; }), true); void ValidateOpening() { start.IsEnabled = decimal.TryParse(opening.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var value) && PosRules.ValidMoney(value); } opening.TextChanged += (_, __) => ValidateOpening(); ValidateOpening(); w.Loaded += (_, __) => opening.Focus(); }
            else if (shift.PendingReview) { CashCard(body, out var pending); var h = Text(pending, "Awaiting Manager review"); h.FontSize = 22; h.FontWeight = FontWeights.SemiBold; Text(pending, $"Shift #{shift.Id} · {shift.Cashier}\nYour original count is locked. No new sales or refunds can be recorded on this shift. Ask a Manager to sign in and review it. Refresh the POS after approval."); }
            else
            {
                Text(body, $"Shift #{shift.Id} · {shift.Cashier} · opened {shift.Opened:yyyy-MM-dd HH:mm}");
                CashCard(body, out var intro); Text(intro, "01  Count the physical cash drawer. Enter number of pieces, not values. Expected cash and variance are hidden. Enter zero where none are present.");
                var ds = PosRules.CashCountDenominations(); var boxes = new TextBox[ds.Length]; var columns = new System.Windows.Controls.Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition()); columns.ColumnDefinitions.Add(new ColumnDefinition()); body.Children.Add(columns);
                var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; var right = new StackPanel { Margin = new Thickness(8, 0, 0, 0) }; System.Windows.Controls.Grid.SetColumn(right, 1); columns.Children.Add(left); columns.Children.Add(right);
                CashCard(left, out var bank); CashCard(right, out var coins); var bh = Text(bank, "BANKNOTES · LKR"); bh.FontWeight = FontWeights.SemiBold; bh.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor"); var ch = Text(coins, "COINS · LKR"); ch.FontWeight = FontWeights.SemiBold; ch.SetResourceReference(TextBlock.ForegroundProperty, "WarningColor");
                // Compact inline rows with a live value subtotal. Legacy notes/coins are optional; count only actual cash.
                var values = new TextBlock[ds.Length];
                for (int i = 0; i < ds.Length; i++)
                {
                    int j = i; var panel = i < 8 ? bank : coins; var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), LastChildFill = true }; panel.Children.Add(row);
                    var value = new TextBlock { Width = 108, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = "0.00" }; value.SetResourceReference(TextBlock.ForegroundProperty, "TextColor"); DockPanel.SetDock(value, Dock.Right); row.Children.Add(value); values[j] = value;
                    var label = new TextBlock { Width = 105, VerticalAlignment = VerticalAlignment.Center, Text = ds[j] >= 1 ? "Rs. " + ds[j].ToString("N0") : (ds[j] * 100).ToString("0") + " cents" }; if (ds[j] == 200) label.Text += " (legacy)"; label.SetResourceReference(TextBlock.ForegroundProperty, "TextColor"); DockPanel.SetDock(label, Dock.Left); row.Children.Add(label);
                    var input = new TextBox { Text = "0", MaxLength = 7, MinHeight = 28, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(4, 0, 4, 0), TextAlignment = TextAlignment.Right }; input.SetResourceReference(Control.BackgroundProperty, "InputColor"); input.SetResourceReference(Control.ForegroundProperty, "TextColor"); input.SetResourceReference(Control.BorderBrushProperty, "BorderColor"); input.GotKeyboardFocus += (_, __) => input.SelectAll(); row.Children.Add(input); boxes[j] = input;
                }
                CashCard(body, out var summary); Text(summary, "02  Counted cash total · LKR"); var total = Text(summary, "0.00"); total.FontSize = 30; total.FontWeight = FontWeights.Bold;
                var note = Field(body, "Count declaration / observations (required)", "", 500); Text(body, "Example: Counted the physical drawer; no unusual transactions observed. Record any known issue here.");
                var certify = new CheckBox { Content = "I counted the physical drawer and confirm these quantities are correct.", Margin = new Thickness(0, 8, 0, 8) }; certify.SetResourceReference(Control.ForegroundProperty, "TextColor"); body.Children.Add(certify);
                Text(body, "Submission is final. Exact counts close automatically. Any discrepancy locks the shift until a different Manager reviews it.");
                int[] ReadCounts() { var result = new int[ds.Length]; for (int i = 0; i < ds.Length; i++) { if (!int.TryParse(boxes[i].Text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out result[i]) || result[i] < 0 || result[i] > 1000000) throw new ArgumentException("Enter valid whole cash piece counts (0–1,000,000)."); } return result; }
                var submit = Button(body, "Submit final cash count", () => Guard(w, () => { if (certify.IsChecked != true) throw new ArgumentException("Confirm the physical count first."); var counts = ReadCounts(); decimal actual = PosRules.CashCountTotal(counts); if (MessageBox.Show(w, $"Submit counted cash LKR {actual:N2}? This original count cannot be changed.", "Confirm physical count", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; bool matched = service.SubmitShiftCount(user, shift.Id, counts, note.Text); MessageBox.Show(w, matched ? "Cash count matched. Shift closed successfully." : "Cash count saved and locked. A different Manager must review this shift.", "Cash reconciliation", MessageBoxButton.OK, MessageBoxImage.Information); w.DialogResult = true; }), true);
                void Update() { try { var counts = ReadCounts(); for (int i = 0; i < ds.Length; i++) values[i].Text = (counts[i] * ds[i]).ToString("N2"); total.Text = PosRules.CashCountTotal(counts).ToString("N2"); submit.IsEnabled = certify.IsChecked == true && !string.IsNullOrWhiteSpace(note.Text); } catch { total.Text = "Invalid count"; submit.IsEnabled = false; } }
                foreach (var b in boxes) b.TextChanged += (_, __) => Update(); note.TextChanged += (_, __) => Update(); certify.Checked += (_, __) => Update(); certify.Unchecked += (_, __) => Update(); Update();
            }
            Button(body, "Close / Cancel", () => w.Close()).IsCancel = true; w.ShowDialog();
        }
        private static void ShowShiftReview(Window owner, User user, PosService service)
        {
            var w = Create(owner, "Manager · shift cash audit", out var body, 1160);
            Text(body, "All pending counts and the latest 200 closed count records. Original counts cannot be edited. Investigate every discrepancy before approval.");
            var cards = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 8) };
            for (int i = 0; i < 3; i++) cards.ColumnDefinitions.Add(new ColumnDefinition()); body.Children.Add(cards);
            TextBlock Metric(int index, string title, string resource) { var holder = new StackPanel { Margin = new Thickness(3) }; System.Windows.Controls.Grid.SetColumn(holder, index); cards.Children.Add(holder); CashCard(holder, out var inner); Text(inner, title); var v = Text(inner, "0"); v.FontSize = 24; v.FontWeight = FontWeights.SemiBold; v.SetResourceReference(TextBlock.ForegroundProperty, resource); return v; }
            var pendingMetric = Metric(0, "Awaiting review", "WarningColor"); var shortageMetric = Metric(1, "Pending shortage · LKR", "DangerColor"); var overageMetric = Metric(2, "Pending overage · LKR", "SuccessColor");
            var filters = new WrapPanel(); body.Children.Add(filters);
            Text(filters, "Show: "); var filter = new ComboBox { MinWidth = 180, Margin = new Thickness(6, 0, 10, 4), ItemsSource = new[] { "Awaiting review", "All records", "Matched", "Shortage", "Overage", "Auto closed", "Manager approved", "Legacy self-close" }, SelectedIndex = 0 }; filter.SetResourceReference(Control.BackgroundProperty, "InputColor"); filter.SetResourceReference(Control.ForegroundProperty, "TextColor"); filters.Children.Add(filter);
            var shown = Text(filters, "");
            var g = Grid(body, ("Shift", "ShiftId", ""), ("Cashier", "Cashier", ""), ("Submitted", "Submitted", "MM-dd HH:mm"), ("Expected", "Expected", "N2"), ("Counted", "Counted", "N2"), ("Variance", "Variance", "N2"), ("Difference", "DifferenceType", ""), ("Review status", "ReviewStatus", ""));
            g.Height = 260; g.Columns[0].Width = new DataGridLength(52); g.Columns[7].Width = new DataGridLength(145); g.Columns[1].Width = new DataGridLength(145);
            CashCard(body, out var detail); var h = Text(detail, "Select a submitted count"); h.FontSize = 20; h.FontWeight = FontWeights.SemiBold; var totals = Text(detail, ""); totals.FontSize = 16; totals.FontWeight = FontWeights.SemiBold; var breakdown = Text(detail, ""); var declaration = Text(detail, ""); var note = Field(body, "Manager review / discrepancy explanation (required)");
            var verified = new CheckBox { Content = "I independently verified the physical count and investigated any discrepancy.", Margin = new Thickness(0, 8, 0, 8) }; verified.SetResourceReference(Control.ForegroundProperty, "TextColor"); body.Children.Add(verified);
            Button? approve = null; var rows = new List<ShiftCashReview>();
            void Reset() { h.Text = "Select a submitted count"; totals.Text = breakdown.Text = declaration.Text = ""; note.Clear(); verified.IsChecked = false; note.IsEnabled = verified.IsEnabled = false; if (approve != null) approve.IsEnabled = false; }
            void ApplyFilter() { string mode = filter.SelectedItem as string ?? "Awaiting review"; var list = rows.Where(a => mode switch { "Awaiting review" => a.Status == "Pending", "All records" => true, "Matched" => a.Variance == 0, "Shortage" => a.Variance < 0, "Overage" => a.Variance > 0, "Auto closed" => a.Status == "AutoClosed", "Manager approved" => a.Status == "Approved", "Legacy self-close" => a.Status == "ManagerSelfClosed", _ => false }).ToList(); g.ItemsSource = list; g.SelectedIndex = -1; shown.Text = $"{list.Count:N0} shown"; Reset(); }
            void Reload() { rows = service.ShiftCountHistory(user); var pending = rows.Where(a => a.Status == "Pending").ToList(); pendingMetric.Text = pending.Count.ToString("N0"); shortageMetric.Text = (-pending.Where(a => a.Variance < 0).Sum(a => a.Variance)).ToString("N2"); overageMetric.Text = pending.Where(a => a.Variance > 0).Sum(a => a.Variance).ToString("N2"); ApplyFilter(); }
            filter.SelectionChanged += (_, __) => ApplyFilter();
            g.SelectionChanged += (_, __) => {
                if (g.SelectedItem is not ShiftCashReview a) { Reset(); return; }
                h.Text = $"Shift #{a.ShiftId} · {a.Cashier} · {a.Submitted:yyyy-MM-dd HH:mm}";
                totals.Text = $"Expected: LKR {a.Expected:N2}    Counted: LKR {a.Counted:N2}    {a.DifferenceType.ToUpperInvariant()}: LKR {Math.Abs(a.Variance):N2}";
                totals.SetResourceReference(TextBlock.ForegroundProperty, a.Variance < 0 ? "DangerColor" : a.Variance > 0 ? "WarningColor" : "SuccessColor");
                var ds = PosRules.CashCountDenominations(); breakdown.Text = a.Counts.Length == ds.Length ? string.Join("  |  ", ds.Select((d, i) => a.Counts[i] == 0 ? "" : $"Rs. {d:0.##} × {a.Counts[i]}").Where(x => x.Length > 0)) : "Invalid stored count"; if (breakdown.Text.Length == 0) breakdown.Text = "Zero physical cash";
                declaration.Text = "Cashier declaration: " + a.Note + "\nReview: " + a.ReviewStatus + (a.Status == "AutoClosed" ? " · Exact match; no Manager approval required." : " · " + a.Reviewer + " · " + (a.Reviewed?.ToString("yyyy-MM-dd HH:mm") ?? "") + " · " + a.ReviewNote);
                note.Clear(); verified.IsChecked = false; bool allowed = a.Status == "Pending" && PosRules.CanApproveShift(user.Role, user.UserId, a.SubmittedBy); note.IsEnabled = verified.IsEnabled = allowed; if (approve != null) approve.IsEnabled = allowed;
            };
            var actions = new WrapPanel(); body.Children.Add(actions); approve = Button(actions, "Approve original count & close shift", () => Guard(w, () => { if (g.SelectedItem is not ShiftCashReview a || a.Status != "Pending") throw new ArgumentException("Select a pending count."); if (verified.IsChecked != true) throw new ArgumentException("Independently verify the physical cash before approving."); if (MessageBox.Show(w, "Approve this original count and permanently close the shift?", "Approve shift", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; service.ApproveShiftCount(user, a.ShiftId, note.Text); Reload(); }), true); Button(actions, "Refresh", () => Guard(w, Reload)); Button(actions, "Close", () => w.Close()).IsCancel = true; Reload(); w.ShowDialog();
        }
        public static void ShowRefund(Window? owner, User user, PosService service, string receiptNumber)
        {
            var w = Create(owner, "Receipt-linked return / refund", out var body, 760); Text(body, "Manager only. One receipt line per refund. Returned goods must be segregated for inspection; this operation does not restore sellable stock.");
            var receipt = Field(body, "Original POS receipt number", receiptNumber, 40); var g = Grid(body, ("Product", "Name", ""), ("Unit", "Unit", ""), ("Sold", "Sold", "0.###"), ("Returned", "Returned", "0.###"), ("Remaining", "Remaining", "0.###"));
            var qty = Field(body, "Return quantity"); var reason = Field(body, "Reason"); var reference = Field(body, "External card refund reference (card only; no card number)", "", 100); var status = Text(body, "Load the original receipt, select a line and request a quote.");
            string number = "REF-" + Guid.NewGuid().ToString("N"), loadedReceipt = ""; decimal? quote = null; int itemId = 0; decimal quotedQty = 0; string quotedReceipt = "", quotedReason = ""; bool uncertain = false, completed = false;
            var actions = new WrapPanel(); body.Children.Add(actions);
            var load = Button(actions, "Load receipt", () => Guard(w, () => { loadedReceipt = receipt.Text.Trim(); g.ItemsSource = service.RefundLines(user, loadedReceipt); quote = null; status.Text = "Select the product to return."; }));
            g.SelectionChanged += (_, __) => { if (!uncertain && g.SelectedItem is RefundLine line) { qty.Text = line.Remaining.ToString("0.###", CultureInfo.CurrentCulture); quote = null; } };
            var quoteBtn = Button(actions, "Calculate refund", () => Guard(w, () => { if (receipt.Text.Trim() != loadedReceipt) throw new ArgumentException("Load the receipt first."); var line = g.SelectedItem as RefundLine ?? throw new ArgumentException("Select a receipt item."); quotedReceipt = loadedReceipt; itemId = line.ItemId; quotedQty = Read(qty.Text); quotedReason = reason.Text; var r = service.Refund(user, number, quotedReceipt, itemId, quotedQty, quotedReason, reference.Text); quote = r.Amount; status.Text = $"Refund due LKR {r.Amount:N2} via {r.Method}. For cash, record first, then hand over cash. For card, record the approved external refund reference."; }));
            Button? confirm = null; confirm = Button(actions, "Record refund", () => Guard(w, () => {
                if (completed) return; if (!quote.HasValue) throw new ArgumentException("Calculate refund first."); if (!uncertain && (receipt.Text.Trim() != quotedReceipt || g.SelectedItem is not RefundLine line || line.ItemId != itemId || Read(qty.Text) != quotedQty || reason.Text != quotedReason)) throw new ArgumentException("Refund details changed. Calculate again.");
                if (!uncertain && MessageBox.Show(w, $"Record refund of LKR {quote.Value:N2}? Do not issue cash twice. Card reference must be from approved external refund.", "Confirm refund", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                try { var r = service.Refund(user, number, quotedReceipt, itemId, quotedQty, quotedReason, reference.Text, quote); completed = true; uncertain = false; MessageBox.Show(w, $"Refund recorded: {r.Number}\nLKR {r.Amount:N2} · {r.Method}\nIf cash has not yet been handed over, issue it once. Do not restock automatically."); w.DialogResult = true; }
                catch (CheckoutUncertainException e) { uncertain = true; receipt.IsEnabled = g.IsEnabled = qty.IsEnabled = reason.IsEnabled = reference.IsEnabled = load.IsEnabled = quoteBtn.IsEnabled = false; confirm!.Content = "Retry same refund"; status.Text = e.Message; }
            }), true);
            Button(actions, "Close", () => w.Close()); w.Closing += (_, e) => { if (uncertain && !completed && MessageBox.Show(w, "Refund result uncertain. Keep identifier " + number + " and verify pos_refunds before issuing another refund. Close anyway?", "Uncertain refund", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) e.Cancel = true; };
            if (receiptNumber.Length > 0) { loadedReceipt = receiptNumber; g.ItemsSource = service.RefundLines(user, receiptNumber); }
            w.ShowDialog();
        }
    }
}
