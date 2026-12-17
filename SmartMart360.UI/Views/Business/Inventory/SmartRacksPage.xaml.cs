using System;
using System.Globalization;
using System.Collections.Generic;
using System.Windows.Shapes;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Inventory;
using SmartMart360.Core.Services.Business.Inventory;
using SmartMart360.Data.Services.Business.Inventory;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Inventory
{
    public partial class SmartRacksPage : UserControl
    {
        private readonly User currentUser;
        private readonly SmartRackService service = new();
        private RackSnapshot? snapshot;
        private bool ready, busy, binding, chartThemeQueued;
        private SmartRack? Selected => RackGrid.SelectedItem as SmartRack;
        private RackBatch? SelectedBatch => BatchGrid.SelectedItem as RackBatch;
        private bool Manager => SmartRackRules.CanConfigure(currentUser.Role);

        public SmartRacksPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            FilterBox.ItemsSource = new[] { "All racks", "Needs attention", "Ready", "Refill required", "Empty", "Restricted stock", "Product inactive", "Inactive" };
            FilterBox.SelectedIndex = 0;
            HeatDirection.ItemsSource = new[] { "All movements", "To Rack", "To Warehouse" };
            HeatDirection.SelectedIndex = 0;
            EditButton.Visibility = Manager ? Visibility.Visible : Visibility.Collapsed;
            NewButton.Visibility = Manager ? Visibility.Visible : Visibility.Collapsed;
            ready = true;
            SetButtons();
        }
        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (snapshot == null) await ReloadAsync();
            else { RenderDashboard(); UpdateCapacitySegments(Selected); }
        }
        private async void Refresh_Click(object sender, RoutedEventArgs e) { Notice.Visibility = Visibility.Collapsed; await ReloadAsync(Selected?.RackId); }
        private void ShowNotice(string text, bool error)
        {
            Notice.Text = text;
            Notice.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerColor" : "SuccessColor");
            Notice.Visibility = Visibility.Visible;
        }
        private async Task ReloadAsync(int? keepId = null)
        {
            if (busy) return;
            busy = true; SetButtons();
            try
            {
                snapshot = await Task.Run(() => service.Load(currentUser));
                int active = snapshot.Racks.Count(r => r.Active && r.ProductActive);
                int good = snapshot.Racks.Count(r => r.Status == "Ready");
                int refill = snapshot.Racks.Count(r => r.Status == "Refill required" || r.Status == "Empty");
                int restricted = snapshot.Racks.Count(r => r.Restricted > 0);
                Metrics.Text = $"{snapshot.Racks.Count} racks   |   {good} ready   |   {refill} refill / empty   |   {restricted} restricted";
                ReadyProgress.Value = active == 0 ? 0 : good * 100.0 / active;
                ReadyText.Text = $"{good} of {active} active racks with active products are ready.";
                RenderDashboard();
                RefreshStamp.Text = "Updated " + DateTime.Now.ToString("HH:mm:ss");
                ApplyFilter(keepId);
            }
            catch (Exception ex)
            {
                snapshot = null; RackGrid.ItemsSource = null; ShowDetails();
                DirectoryEmpty.Text = "Rack data unavailable. Refresh to retry."; DirectoryEmpty.Visibility = Visibility.Visible; RackGrid.Height = 80;
                RenderDashboard(); RefreshStamp.Text = "Load failed"; CountText.Text = "No data";
                Metrics.Text = "Stock data unavailable"; ReadyProgress.Value = 0; ReadyText.Text = "Refresh to retry.";
                ShowNotice(ex.Message, true);
            }
            finally { busy = false; SetButtons(); }
        }
        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (ready && !binding && !busy) ApplyFilter(Selected?.RackId);
        }
        private void ApplyFilter(int? keepId = null)
        {
            if (snapshot == null) return;
            string term = SearchBox.Text.Trim(); string filter = FilterBox.SelectedItem as string ?? "All racks";
            var rows = snapshot.Racks.Where(r => (filter == "All racks" || (filter == "Needs attention" ? r.Status == "Refill required" || r.Status == "Empty" || r.Restricted > 0 || r.Status == "Product inactive" : r.Status == filter)) &&
                (term.Length == 0 || (r.Code + " " + r.Name + " " + r.ProductName).Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            binding = true;
            try { RackGrid.ItemsSource = rows; RackGrid.SelectedItem = rows.FirstOrDefault(r => r.RackId == keepId) ?? rows.FirstOrDefault(); }
            finally { binding = false; }
            CountText.Text = $"{rows.Count} of {snapshot.Racks.Count} racks";
            DirectoryEmpty.Text = snapshot.Racks.Count == 0 ? (Manager ? "No racks yet. Click + New rack to get started." : "No racks configured. Ask a manager to create one.") : "No racks match your search or status filter.";
            DirectoryEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RackGrid.Height = rows.Count == 0 ? 80 : 245;
            ShowDetails();
        }
        private void Rack_Changed(object sender, SelectionChangedEventArgs e) { if (ready && !binding) ShowDetails(); }
        private string Q(decimal value, string unit) => $"{value:0.###} {unit}";
        private void ShowDetails()
        {
            if (!ready) return;
            var rack = Selected;
            binding = true;
            try
            {
                DetailTitle.Text = rack == null ? "Select a rack" : rack.Code + " · " + rack.Name;
                DetailSubtitle.Text = rack == null ? "Create a rack or select a record from the directory." : rack.ProductName + " · " + rack.Status;
                PhysicalText.Text = rack == null ? "—" : Q(rack.Quantity, rack.Unit);
                UsableText.Text = rack == null ? "—" : Q(rack.Usable, rack.Unit);
                RestrictedText.Text = rack == null ? "—" : Q(rack.Restricted, rack.Unit);
                RackProgress.Value = (double)(rack?.FillPercent ?? 0);
                UpdateCapacitySegments(rack);
                AvailabilityText.Text = rack == null ? "" : $"Free space: {Q(rack.Space, rack.Unit)}   |   Warehouse usable: {Q(rack.WarehouseUsable, rack.Unit)}   |   Refill at: {Q(rack.RefillLevel, rack.Unit)}";
                BatchGrid.ItemsSource = snapshot?.Batches.Where(b => b.RackId == rack?.RackId).ToList();
                HistoryGrid.ItemsSource = snapshot?.Transfers.Where(t => t.RackId == rack?.RackId).ToList();
                BatchGrid.SelectedItem = null; TransferQty.Text = rack == null || !rack.Active || !rack.ProductActive || SmartRackRules.MaxFill(rack.Space, rack.WarehouseUsable, rack.AllowsDecimal) <= 0 ? "" : SmartRackRules.MaxFill(rack.Space, rack.WarehouseUsable, rack.AllowsDecimal).ToString("0.###", CultureInfo.InvariantCulture); ReturnQty.Text = ""; ReturnLabel.Text = "No batch selected";
                RackDetailsBody.Visibility = rack == null ? Visibility.Collapsed : Visibility.Visible;
                BatchEmpty.Visibility = BatchGrid.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                BatchGrid.Height = BatchGrid.Items.Count == 0 ? 80 : 185;
                HistoryEmpty.Text = rack == null ? "Select a rack to view its transfer history." : "No transfers recorded for this rack yet.";
                HistoryEmpty.Visibility = HistoryGrid.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                HistoryGrid.Height = HistoryGrid.Items.Count == 0 ? 80 : 210;
            }
            finally { binding = false; }
            SetButtons();
        }
        private async void New_Click(object sender, RoutedEventArgs e) => await OpenRackDialogAsync(null);
        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is SmartRack rack) await OpenRackDialogAsync(rack);
        }
        private async Task OpenRackDialogAsync(SmartRack? rack)
        {
            if (!Manager || busy || snapshot == null) return;
            int? requestedId = rack?.RackId;
            await ReloadAsync(requestedId);
            if (snapshot == null) return;
            rack = requestedId.HasValue ? snapshot.Racks.FirstOrDefault(r => r.RackId == requestedId.Value) : null;
            if (requestedId.HasValue && rack == null) { ShowNotice("Rack no longer exists. Refresh.", true); return; }
            var dialog = new SmartRackDialog(currentUser, service, snapshot.Products, rack);
            if (Window.GetWindow(this) is Window owner) dialog.Owner = owner;
            if (dialog.ShowDialog() != true) return;
            // Clear filters on create so the newly saved rack is visible.
            if (rack == null)
            {
                binding = true;
                try { SearchBox.Text = ""; FilterBox.SelectedIndex = 0; }
                finally { binding = false; }
            }
            await ReloadAsync(rack?.RackId);
            if (snapshot != null)
            {
                var saved = snapshot.Racks.FirstOrDefault(r => string.Equals(r.Code, dialog.SavedCode, StringComparison.OrdinalIgnoreCase));
                if (saved != null)
                {
                    if (!RackGrid.Items.Contains(saved))
                    {
                        binding = true;
                        try { SearchBox.Text = ""; FilterBox.SelectedIndex = 0; }
                        finally { binding = false; }
                        ApplyFilter(saved.RackId);
                    }
                    RackGrid.SelectedItem = saved;
                }
                ShowNotice("Rack configuration saved.", false);
                ScrollToSection(DirectoryPanel);
            }
        }
        private void Batch_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || binding) return;
            ReturnQty.Text = SelectedBatch is RackBatch selectedBatch ? selectedBatch.Quantity.ToString("0.###", CultureInfo.InvariantCulture) : "";
            ReturnLabel.Text = SelectedBatch is RackBatch b && Selected is SmartRack r ? b.BatchLabel + " · " + Q(b.Quantity, r.Unit) : "No batch selected";
            SetButtons();
        }
        private void Qty_Changed(object sender, TextChangedEventArgs e) { if (ready && !binding) SetButtons(); }
        private static bool Parse(string text, out decimal value) => decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        private void SetButtons()
        {
            if (!ready) return;
            bool available = !busy && snapshot != null;
            var rack = Selected; var batch = SelectedBatch;
            RefreshButton.IsEnabled = !busy; RackGrid.IsEnabled = available; BatchGrid.IsEnabled = available;
            SearchBox.IsEnabled = available; FilterBox.IsEnabled = available;
            NewButton.IsEnabled = available && Manager; EditButton.IsEnabled = available && Manager && rack != null;
            decimal maxFill = rack == null ? 0 : SmartRackRules.MaxFill(rack.Space, rack.WarehouseUsable, rack.AllowsDecimal);
            bool canFill = available && rack != null && rack.Active && rack.ProductActive && maxFill > 0;
            TransferHint.Text = rack == null ? "Select a rack first." : !rack.Active || !rack.ProductActive ? "Rack or assigned product/unit is inactive." : rack.Space <= 0 ? "Rack is full. Return stock before replenishing." : maxFill <= 0 ? "No usable warehouse stock for this product. Receive stock through GRN or check expiry/recall restrictions." : $"Maximum fill now: {Q(maxFill, rack.Unit)} · shortage to full: {Q(rack.Space - maxFill, rack.Unit)}. Quantity is prefilled; review before confirming.";
            TransferHint.SetResourceReference(TextBlock.ForegroundProperty, canFill ? "SecondaryTextColor" : "DangerColor");
            TransferPreview.Text = "";
            TransferQty.IsEnabled = canFill; FillButton.IsEnabled = canFill;
            TransferButton.IsEnabled = canFill && rack != null && Parse(TransferQty.Text, out decimal q) && SmartRackRules.ValidQuantity(q, rack.AllowsDecimal) && q <= rack.Space && q <= rack.WarehouseUsable;
            if (rack != null && canFill)
            {
                if (Parse(TransferQty.Text, out decimal proposed) && SmartRackRules.ValidQuantity(proposed, rack.AllowsDecimal) && proposed <= maxFill)
                    TransferPreview.Text = $"After transfer: rack {Q(rack.Quantity + proposed, rack.Unit)} / {Q(rack.Capacity, rack.Unit)} · warehouse usable {Q(rack.WarehouseUsable - proposed, rack.Unit)}.";
                else TransferPreview.Text = "Enter a positive base-unit quantity within the maximum shown above.";
            }
            ReturnHint.Text = rack == null ? "Select a rack first." : rack.Quantity == 0 ? "This rack is empty. There is no stock to return." : batch == null ? "Select a batch below to auto-fill its return quantity. Restricted stock can be returned too." : $"Selected batch: {Q(batch.Quantity, rack.Unit)} available to return. Review before confirming.";
            bool canReturn = available && rack != null && batch != null && batch.Quantity > 0;
            ReturnQty.IsEnabled = canReturn; ReturnFullButton.IsEnabled = canReturn;
            ReturnButton.IsEnabled = canReturn && rack != null && batch != null && Parse(ReturnQty.Text, out decimal ret) && SmartRackRules.ValidQuantity(ret, rack.AllowsDecimal) && ret <= batch.Quantity;
        }
        private void Fill_Click(object sender, RoutedEventArgs e) { if (Selected is SmartRack r) TransferQty.Text = SmartRackRules.MaxFill(r.Space, r.WarehouseUsable, r.AllowsDecimal).ToString("0.###", CultureInfo.InvariantCulture); }
        private void ReturnFull_Click(object sender, RoutedEventArgs e) { if (SelectedBatch is RackBatch b) ReturnQty.Text = b.Quantity.ToString("0.###", CultureInfo.InvariantCulture); }
        private async void Transfer_Click(object sender, RoutedEventArgs e)
        {
            if (busy || !TransferButton.IsEnabled || Selected is not SmartRack rack || !Parse(TransferQty.Text, out decimal qty)) return;
            if (MessageBox.Show($"Move {Q(qty, rack.Unit)} of {rack.ProductName} to {rack.Code} using FEFO?\n\nRack: {Q(rack.Quantity, rack.Unit)} → {Q(rack.Quantity + qty, rack.Unit)}\nWarehouse usable: {Q(rack.WarehouseUsable, rack.Unit)} → {Q(rack.WarehouseUsable - qty, rack.Unit)}\n\nQuantities will be rechecked before saving.", "Confirm transfer", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await WriteAsync(() => service.Transfer(currentUser, rack.RackId, rack.ProductId, qty, true), rack.RackId, "Stock transferred to rack.");
        }
        private async void Return_Click(object sender, RoutedEventArgs e)
        {
            if (busy || !ReturnButton.IsEnabled || Selected is not SmartRack rack || SelectedBatch is not RackBatch batch || !Parse(ReturnQty.Text, out decimal qty)) return;
            if (MessageBox.Show($"Return {Q(qty, rack.Unit)} from {rack.Code}, {batch.BatchLabel}, to warehouse? Restricted batches remain restricted.", "Confirm return", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await WriteAsync(() => service.Transfer(currentUser, rack.RackId, rack.ProductId, qty, false, batch.BatchId), rack.RackId, "Stock returned to warehouse.");
        }
        private async Task WriteAsync(Action action, int? id, string success)
        {
            if (busy) return;
            busy = true; SetButtons();
            string message = success; bool error = false;
            try { await Task.Run(action); }
            catch (Exception ex) { message = ex.Message; error = true; }
            finally { busy = false; }
            await ReloadAsync(id);
            if (snapshot != null) ShowNotice(message, error);
            Notice.BringIntoView();
        }

        private void Jump_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
            switch (button.Tag as string)
            {
                case "overview": PageScroll.ScrollToTop(); break;
                case "directory": ScrollToSection(DirectoryPanel); break;
                case "operations": ScrollToSection(OperationsPanel); break;
                case "history": ScrollToSection(HistoryPanel); break;
            }
        }
        private void ScrollToSection(FrameworkElement section)
        {
            PageScroll.UpdateLayout();
            if (PageScroll.Content is Visual content)
            {
                var position = section.TransformToAncestor(content).Transform(new Point(0, 0));
                PageScroll.ScrollToVerticalOffset(Math.Max(0, position.Y));
            }
        }
        private void Attention_Click(object sender, RoutedEventArgs e)
        {
            if (!busy && snapshot != null) FilterBox.SelectedItem = "Needs attention";
        }
        private static TextBlock ChartText(string text, string resource = "TextColor", double size = 12)
        {
            var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
            label.SetResourceReference(TextBlock.ForegroundProperty, resource);
            return label;
        }
        // WPF resources change when the application changes theme. LiveCharts paints
        // are Skia objects, so recreate them after the new resources are applied.
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (!ready || chartThemeQueued || (e.Property != ForegroundProperty && e.Property != BackgroundProperty)) return;
            chartThemeQueued = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                chartThemeQueued = false;
                if (!IsLoaded) return;
                RenderDashboard();
                UpdateCapacitySegments(Selected);
            }));
        }
        private SKColor ChartColor(string key, SKColor fallback)
        {
            if (TryFindResource(key) is SolidColorBrush brush)
            {
                var color = brush.Color;
                return new SKColor(color.R, color.G, color.B, color.A);
            }
            return fallback;
        }
        private SolidColorPaint Paint(string key, SKColor fallback) => new SolidColorPaint(ChartColor(key, fallback));
        private SolidColorPaint AxisText() => Paint("SecondaryTextColor", new SKColor(100, 116, 139));
        private SolidColorPaint GridPaint() => new SolidColorPaint(ChartColor("BorderColor", new SKColor(203, 213, 225)), 1);
        private SolidColorPaint PrimaryPaint() => Paint("PrimaryColor", new SKColor(37, 99, 235));
        private SolidColorPaint UsablePaint() => Paint("SuccessColor", new SKColor(22, 163, 74));
        private SolidColorPaint RestrictedPaint() => Paint("DangerColor", new SKColor(220, 38, 38));
        private SolidColorPaint WarningPaint() => Paint("WarningColor", new SKColor(217, 119, 6));
        private SolidColorPaint FreePaint() => Paint("SecondaryTextColor", new SKColor(100, 116, 139));
        private void ApplyChartTheme()
        {
            StatusRing.TooltipTextPaint = Paint("TextColor", SKColors.Black);
            StatusRing.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
            StatusRing.TooltipTextSize = 12;
            SelectedCapacityChart.TooltipTextPaint = Paint("TextColor", SKColors.Black);
            SelectedCapacityChart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
            SelectedCapacityChart.TooltipTextSize = 12;
            foreach (var chart in new[] { CapacityChart, ActivityChart })
            {
                chart.TooltipTextPaint = Paint("TextColor", SKColors.Black);
                chart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
                chart.TooltipTextSize = 12;
            }
        }
        private void RenderDashboard()
        {
            ApplyChartTheme();
            StatusLegend.Children.Clear();
            var racks = snapshot?.Racks;
            if (racks == null)
            {
                TotalKpi.Text = ReadyKpi.Text = RefillKpi.Text = RestrictedKpi.Text = RingTotal.Text = "—";
                StatusRing.Series = Array.Empty<ISeries>();
                StatusRing.Visibility = Visibility.Hidden; StatusPlaceholder.Visibility = Visibility.Visible; RingCaption.Text = "unavailable";
                CapacityChart.Visibility = ActivityChart.Visibility = Visibility.Hidden; HeatPlot.Height = 125;
                StatusLegend.Children.Add(ChartText("Data unavailable", "SecondaryTextColor"));
                CapacityChart.Series = Array.Empty<ISeries>();
                ActivityChart.Series = Array.Empty<ISeries>();
                CapacityEmpty.Text = "Refresh to load rack capacity.";
                CapacityEmpty.Visibility = Visibility.Visible;
                HeatSummary.Text = "Transfer data unavailable.";
                ActivityEmpty.Text = "Transfer data unavailable.";
                ActivityEmpty.Visibility = Visibility.Visible;
                return;
            }
            int total = racks.Count, readyCount = racks.Count(r => r.Status == "Ready"), refill = racks.Count(r => r.Status == "Refill required" || r.Status == "Empty"), blocked = racks.Count(r => r.Status == "Restricted stock"), other = total - readyCount - refill - blocked;
            TotalKpi.Text = RingTotal.Text = total.ToString(); ReadyKpi.Text = readyCount.ToString(); RefillKpi.Text = refill.ToString(); RestrictedKpi.Text = racks.Count(r => r.Restricted > 0).ToString();
            var groups = new[] { ("Ready", readyCount, "SuccessColor", new SKColor(22, 163, 74)), ("Refill / empty", refill, "WarningColor", new SKColor(217, 119, 6)), ("Restricted", blocked, "DangerColor", new SKColor(220, 38, 38)), ("Inactive / disabled", other, "SecondaryTextColor", new SKColor(100, 116, 139)) };
            var series = new List<ISeries>();
            foreach (var (name, count, resource, fallback) in groups)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
                var dot = new Ellipse { Width = 9, Height = 9, Margin = new Thickness(0, 0, 7, 0) }; dot.SetResourceReference(Shape.FillProperty, resource); row.Children.Add(dot);
                row.Children.Add(ChartText($"{name} · {count} ({(total == 0 ? 0 : count * 100.0 / total):0.#}%)")); StatusLegend.Children.Add(row);
                if (count > 0)
                {
                    int groupCount = count;
                    series.Add(new PieSeries<int> { Name = name, Values = new[] { count }, InnerRadius = 48, Fill = Paint(resource, fallback), Stroke = null, ToolTipLabelFormatter = _ => $"{groupCount} racks ({groupCount * 100.0 / total:0.#}%)" });
                }
            }
            StatusRing.Series = series;
            StatusRing.Visibility = total == 0 ? Visibility.Hidden : Visibility.Visible;
            StatusPlaceholder.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
            RingCaption.Text = total == 0 ? "no racks yet" : "racks";
            var ranked = racks.Where(r => r.Active && r.ProductActive && r.Capacity > 0)
                .OrderBy(r => r.Restricted > 0 ? 0 : r.Usable <= r.RefillLevel ? 1 : 2)
                .ThenBy(r => r.Usable / r.Capacity).ThenBy(r => r.Code).Take(20).ToList();
            CapacityEmpty.Text = "No active racks to display.";
            CapacityEmpty.Visibility = ranked.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CapacityChart.Visibility = ranked.Count == 0 ? Visibility.Hidden : Visibility.Visible;
            CapacityChart.XAxes = new[] { new Axis { MinLimit = -5, MaxLimit = 105, Labeler = v => $"{v:0}%", LabelsPaint = AxisText(), SeparatorsPaint = GridPaint(), TextSize = 11 } };
            CapacityChart.YAxes = new[] { new Axis { MinLimit = -5, MaxLimit = 105, Labeler = v => $"{v:0}%", LabelsPaint = AxisText(), SeparatorsPaint = GridPaint(), TextSize = 11 } };
            // One named series per rack makes its identity available in the hover tooltip.
            CapacityChart.Series = ranked.Select(r => (ISeries)new ScatterSeries<ObservablePoint>
            {
                Name = r.Code + " · " + r.ProductName,
                Values = new[] { new ObservablePoint((double)r.FillPercent, (double)Math.Min(100, Math.Max(0, r.Usable / r.Capacity * 100))) },
                GeometrySize = 13,
                Fill = r.Restricted > 0 ? RestrictedPaint() : r.Usable <= r.RefillLevel ? WarningPaint() : UsablePaint(),
                Stroke = null
            }).ToArray();
            RenderActivity();
        }
        private void HeatDirection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ready && snapshot != null) RenderActivity();
        }
        private void RenderActivity()
        {
            if (snapshot == null) return;
            DateTime today = DateTime.Today, first = today.AddDays(-6);
            string direction = HeatDirection.SelectedItem as string ?? "All movements";
            var recent = snapshot.Transfers.Where(t => t.Date.Date >= first && t.Date.Date <= today).ToList();
            var selected = recent.Where(t => direction == "All movements" || t.Direction == direction).ToList();
            var counts = selected.GroupBy(t => ((t.Date.Date - first).Days, t.Date.Hour / 4)).ToDictionary(g => g.Key, g => g.Count());
            var cells = new List<WeightedPoint>();
            for (int day = 0; day < 7; day++) for (int band = 0; band < 6; band++)
                cells.Add(new WeightedPoint(day, band, counts.TryGetValue((day, band), out int n) ? n : 0));
            int peak = counts.Count == 0 ? 0 : counts.Values.Max();
            HeatSummary.Text = $"{selected.Count} records · peak {peak} per band | In: {recent.Count(t => t.Direction == "To Rack")} · Out: {recent.Count(t => t.Direction == "To Warehouse")} (all directions)";
            ActivityEmpty.Text = "No matching transfer records in the last 7 days.";
            ActivityEmpty.Visibility = selected.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ActivityChart.Visibility = selected.Count == 0 ? Visibility.Hidden : Visibility.Visible;
            HeatPlot.Height = selected.Count == 0 ? 125 : 310;
            ActivityChart.XAxes = new[] { new Axis { Labels = Enumerable.Range(0, 7).Select(i => first.AddDays(i).ToString("dd/MM")).ToArray(), MinStep = 1, LabelsPaint = AxisText(), SeparatorsPaint = null, TextSize = 11 } };
            ActivityChart.YAxes = new[] { new Axis { Labels = new[] { "00–04", "04–08", "08–12", "12–16", "16–20", "20–24" }, MinStep = 1, LabelsPaint = AxisText(), SeparatorsPaint = null, TextSize = 11 } };
            ActivityChart.Series = selected.Count == 0 ? Array.Empty<ISeries>() : new ISeries[]
            {
                new HeatSeries<WeightedPoint> { Name="Transfer records", Values=cells, MinValue=0, MaxValue=Math.Max(1,peak), HeatMap=new[] { ChartColor("BorderColor",new SKColor(203,213,225)).AsLvcColor(), new SKColor(20,184,166).AsLvcColor(), new SKColor(79,70,229).AsLvcColor() } }
            };
        }
        private void UpdateCapacitySegments(SmartRack? rack)
        {
            SelectedCapacityEmpty.Visibility = rack == null ? Visibility.Visible : Visibility.Collapsed;
            SelectedCapacityChart.Visibility = rack == null ? Visibility.Hidden : Visibility.Visible;
            CapacityDetail.Text = rack == null ? "" : "Capacity: " + Q(rack.Capacity, rack.Unit) + $" · {rack.FillPercent:0.#}% full";
            GaugePercent.Text = rack == null ? "—" : $"{rack.FillPercent:0.#}%";
            GaugeInsight.Text = rack == null ? "" : $"Usable: {Q(rack.Usable, rack.Unit)}\nRestricted: {Q(rack.Restricted, rack.Unit)}\nFree space: {Q(rack.Space, rack.Unit)}\nRefill threshold: {Q(rack.RefillLevel, rack.Unit)}";
            if (rack == null) { SelectedCapacityChart.Series = Array.Empty<ISeries>(); return; }
            string unit = rack.Unit;
            var parts = new[] { ("Usable", (double)Math.Max(0, rack.Usable), UsablePaint()), ("Restricted", (double)Math.Max(0, rack.Restricted), RestrictedPaint()), ("Free capacity", (double)Math.Max(0, rack.Space), FreePaint()) };
            SelectedCapacityChart.Series = parts.Where(p => p.Item2 > 0).Select(p => (ISeries)new PieSeries<double>
            { Name = p.Item1, Values = new[] { p.Item2 }, InnerRadius = 54, Fill = p.Item3, Stroke = null, ToolTipLabelFormatter = _ => $"{p.Item2:0.###} {unit}" }).ToArray();
        }

        // Let grids scroll independently; at their boundary the outer page scrolls.
        private void PageScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject node) return;
            DataGrid? grid = null;
            for (DependencyObject? item = node; item != null; item = Parent(item)) { if (item is DataGrid dg) { grid = dg; break; } if (item == PageScroll) break; }
            if (grid == null) return;
            var inner = FindViewer(grid);
            bool inside = inner != null && (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight - 0.5);
            if (inside && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
            e.Handled = true;
            PageScroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(PageScroll.ScrollableHeight, PageScroll.VerticalOffset - e.Delta)));
        }
        private static DependencyObject? Parent(DependencyObject node) => node is Visual || node is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        private static ScrollViewer? FindViewer(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) { var child = VisualTreeHelper.GetChild(node, i); if (child is ScrollViewer v) return v; var found = FindViewer(child); if (found != null) return found; }
            return null;
        }
    }
}
