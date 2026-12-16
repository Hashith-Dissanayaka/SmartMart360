using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Analytics;
using SmartMart360.Data.Services.Business.Analytics;
namespace SmartMart360.UI.Views.Dashboards
{
    public partial class ManagerDashboard : UserControl
    {
        private readonly User user;
        private readonly ManagerDashboardService service = new();
        private ManagerDashboardSnapshot? snapshot;
        private int period = 7;
        private bool loading, themeQueued;
        private SKColor chartText;
        private readonly SKColor blue = new(59, 130, 246), green = new(16, 185, 129), amber = new(217, 119, 6), red = new(239, 68, 68), purple = new(139, 92, 246), teal = new(14, 165, 164), slate = new(148, 163, 184);
        private static readonly CultureInfo SriLanka = CultureInfo.GetCultureInfo("en-LK");
        public ManagerDashboard(User currentUser)
        {
            InitializeComponent(); user = currentUser;
            Welcome.Text = "Manager dashboard"; Welcome.ToolTip = user.FullName;
        }
        private async void Page_Loaded(object sender, RoutedEventArgs e)
        { LayoutUpdated -= ThemeChanged; LayoutUpdated += ThemeChanged; ResizePanels(); await Refresh(); }
        private void Page_Unloaded(object sender, RoutedEventArgs e) { LayoutUpdated -= ThemeChanged; }
        private async void Refresh_Click(object sender, RoutedEventArgs e) => await Refresh();
        private void Week_Click(object sender, RoutedEventArgs e) { period = 7; if (snapshot != null && !loading) Render(); }
        private void Month_Click(object sender, RoutedEventArgs e) { period = 30; if (snapshot != null && !loading) Render(); }
        private async Task Refresh()
        {
            if (loading) return; loading = true; RefreshButton.IsEnabled = false; WeekButton.IsEnabled = false; MonthButton.IsEnabled = false;
            ErrorPanel.Visibility = Visibility.Visible; ErrorTitle.Text = "Loading dashboard"; ErrorMessage.Text = "Loading actual business records…"; Body.Visibility = Visibility.Hidden;
            try
            {
                var data = await Task.Run(() => service.LoadLive(user));
                snapshot = data; if (!IsLoaded) return;
                Body.Visibility = Visibility.Visible; Render(); ErrorPanel.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                snapshot = null; Body.Visibility = Visibility.Hidden; ErrorPanel.Visibility = Visibility.Visible;
                ErrorTitle.Text = "Dashboard unavailable"; ErrorMessage.Text = "Could not load actual data. Check the operational table migrations (including expenses) and your Manager account.\n" + ex.Message;
            }
            finally { loading = false; RefreshButton.IsEnabled = true; WeekButton.IsEnabled = snapshot != null && period != 7; MonthButton.IsEnabled = snapshot != null && period != 30; }
        }
        private void Viewport_SizeChanged(object sender, SizeChangedEventArgs e) => ResizePanels();
        private void ResizePanels()
        {
            if (Body == null || DashboardViewport == null) return;
            double w = DashboardViewport.ActualWidth, h = DashboardViewport.ActualHeight;
            if (w < 1 || h < 1) return;
            // Use the whole viewport; scale uniformly on smaller windows without a page scrollbar.
            double scale = Math.Min(w / 1440.0, h / 740.0);
            if (scale <= 0) return;
            double width = w / scale, height = h / scale;
            if (Math.Abs(Body.Width - width) > 0.5) Body.Width = width;
            if (Math.Abs(Body.Height - height) > 0.5) Body.Height = height;
        }
        private readonly Dictionary<StackPanel, List<string>> detailRows = new();
        private void SaveDetail(StackPanel target, string label, string value, string? detail = null)
        {
            if (!detailRows.TryGetValue(target, out var rows)) detailRows[target] = rows = new List<string>();
            rows.Add(label + "   |   " + value + (string.IsNullOrWhiteSpace(detail) ? "" : "\n" + detail));
        }
        private static int VisibleLimit(StackPanel target) => target.Name switch
        {
            "CategoryLegend" => 5,
            "RackRows" => 4,
            "ExpiryRows" => 2,
            "TopRows" => 5,
            "SlowRows" => 5,
            "AlertRows" => 7,
            "ActivityRows" => 6,
            "ControlRows" => 9,
            _ => 10
        };
        private bool ShowRow(StackPanel target)
        {
            if (detailRows[target].Count <= VisibleLimit(target)) return true;
            if (detailRows[target].Count == VisibleLimit(target) + 1) target.Children.Add(Muted("More records · Details", 10));
            return false;
        }
        private void Details_Click(object sender, RoutedEventArgs e)
        {
            if (snapshot == null || sender is not Button button) return;
            var info = (button.Tag as string) switch
            {
                "SalesPanel" => ("Sales performance", SalesLegend, SalesNote.Text),
                "CategoryPanel" => ("Sales by category", CategoryLegend, "Net sales · selected period"),
                "PaymentPanel" => ("Payment collection", PaymentLegend, PaymentNote.Text),
                "FinancePanel" => ("Financial performance", FinanceLegend, FinanceNote.Text),
                "InventoryPanel" => ("Inventory health", InventoryLegend, StockNote.Text),
                "ExpiryPanel" => ("Expiry and recall", ExpiryRows, ExpiryNote.Text),
                "RackPanel" => ("Smart rack monitor", RackRows, RackNote.Text),
                "TopPanel" => ("Top products", TopRows, "Ranked by net sales · selected period"),
                "SlowPanel" => ("Slow-moving and dead stock", SlowRows, SlowNote.Text + "\nInactivity estimate: 14–59 days / 60+ days"),
                "AlertsPanel" => ("Priority alerts", AlertRows, "Stock, recall, expiry and cash control"),
                "CashPanel" => ("Purchasing and cash control", ControlRows, "Snapshot balances and selected-period cash flow"),
                "RecentPanel" => ("Recent activity", ActivityRows, "Latest transactions returned by the existing live service; not a full ledger"),
                _ => ("Dashboard details", (StackPanel?)null, "")
            };
            if (info.Item2 == null) return;
            var owner = Window.GetWindow(this);
            var dialog = new Window { Title = info.Item1, Width = 650, Height = 540, WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResize, ShowInTaskbar = false };
            if (owner != null) { dialog.Owner = owner; dialog.MaxHeight = Math.Max(200, owner.ActualHeight - 30); dialog.MaxWidth = Math.Max(300, owner.ActualWidth - 30); }
            dialog.SetResourceReference(Control.BackgroundProperty, "BackgroundColor"); dialog.SetResourceReference(Control.ForegroundProperty, "TextColor");
            var layout = new DockPanel { Margin = new Thickness(20) };
            var close = new Button { Content = "Close", Padding = new Thickness(18, 8, 18, 8), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsCancel = true };
            close.Click += (s, args) => dialog.Close(); DockPanel.SetDock(close, Dock.Bottom); layout.Children.Add(close);
            var details = new StackPanel(); details.Children.Add(Text(info.Item1, 22, true)); details.Children.Add(Muted(info.Item3, 12));
            if (detailRows.TryGetValue(info.Item2, out var rows) && rows.Count > 0)
                foreach (string value in rows) { var item = Text(value, 13); item.Margin = new Thickness(0, 8, 0, 8); details.Children.Add(item); var line = new Border { Height = 1 }; line.SetResourceReference(Border.BackgroundProperty, "BorderColor"); details.Children.Add(line); }
            else details.Children.Add(Muted("No data available."));
            layout.Children.Add(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); dialog.Content = layout; dialog.ShowDialog();
        }
        private SKColor ColorFor(string key, SKColor fallback)
        { var b = TryFindResource(key) as SolidColorBrush; return b == null ? fallback : new SKColor(b.Color.R, b.Color.G, b.Color.B, b.Color.A); }
        private SolidColorPaint Paint(string key, SKColor fallback) => new(ColorFor(key, fallback));
        private SolidColorPaint AxisPaint() => Paint("SecondaryTextColor", SKColors.Gray);
        private SolidColorPaint GridPaint() => Paint("BorderColor", new SKColor(203, 213, 225));
        private void ThemeChanged(object? sender, EventArgs e)
        {
            if (snapshot == null || loading || themeQueued || !IsLoaded) return;
            if (ColorFor("TextColor", SKColors.Black).Equals(chartText)) return;
            themeQueued = true; Dispatcher.BeginInvoke(new Action(() => { themeQueued = false; if (IsLoaded && snapshot != null && !loading) Render(); }));
        }
        private static string Money(decimal v) => "LKR " + v.ToString("N2", SriLanka);
        private static string ShortMoney(decimal v) => "Rs. " + v.ToString("N0", SriLanka);
        private static string Number(decimal v) => v.ToString("0.###", SriLanka);
        private static string Pct(decimal part, decimal total) => total > 0 ? (part * 100 / total).ToString("0.0", SriLanka) + "%" : "—";
        private static SolidColorBrush Brush(SKColor c) => new(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));
        private static TextBlock Text(string value, double size = 12, bool bold = false)
        {
            var t = new TextBlock { Text = value, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextColor"); return t;
        }
        private static TextBlock Muted(string value, double size = 11)
        { var t = Text(value, size); t.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor"); return t; }
        private void Empty(StackPanel target, string message = "No data available.") { SaveDetail(target, message, ""); if (ShowRow(target)) target.Children.Add(Muted(message, 10)); }
        private static TextBlock CompactText(string value, double size = 12, bool bold = false)
        { var t = Text(value, size, bold); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = value; return t; }
        private bool Row(StackPanel target, string label, string value, string? detail = null, SKColor? color = null)
        {
            SaveDetail(target, label, value, detail); if (!ShowRow(target)) return false;
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2), ToolTip = label + " · " + value + (string.IsNullOrWhiteSpace(detail) ? "" : "\n" + detail) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = CompactText(label, 11, true); left.Margin = new Thickness(0, 0, 4, 0); grid.Children.Add(left);
            var right = CompactText(value, 11, true); right.TextAlignment = TextAlignment.Right; right.VerticalAlignment = VerticalAlignment.Center; if (color.HasValue) right.SetResourceReference(TextBlock.ForegroundProperty, color.Value.Equals(red) ? "DangerColor" : color.Value.Equals(amber) ? "WarningColor" : color.Value.Equals(green) ? "SuccessColor" : "TextColor"); Grid.SetColumn(right, 1); grid.Children.Add(right); target.Children.Add(grid); return true;
        }
        private void Legend(StackPanel target, string name, string value, SKColor color)
        {
            SaveDetail(target, name, value); if (!ShowRow(target)) return;
            var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            grid.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(2), Background = Brush(color), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            if (target.Name == "CategoryLegend" || target.Name == "PaymentLegend" || target.Name == "InventoryLegend" || target.Name == "FinanceLegend")
            {
                var pair = new StackPanel(); pair.Children.Add(CompactText(name, 10)); pair.Children.Add(CompactText(value, 11, true)); Grid.SetColumn(pair, 1); Grid.SetColumnSpan(pair, 2); grid.Children.Add(pair);
            }
            else { var t = CompactText(name, 11); Grid.SetColumn(t, 1); grid.Children.Add(t); var v = CompactText(value, 11, true); v.TextAlignment = TextAlignment.Right; Grid.SetColumn(v, 2); grid.Children.Add(v); }
            target.Children.Add(grid);
        }
        private void CapacityRow(StackPanel target, DashboardRack r, string product, string unit, SKColor color)
        {
            if (!Row(target, r.Code + " · " + product, $"{r.Fill:0}% · {r.Status}", $"{Number(r.Physical)} / {Number(r.Capacity)} {unit}", color)) return;
            var track = new Grid { Height = 5, Margin = new Thickness(0, 0, 0, 5) };
            var bg = new Border { CornerRadius = new CornerRadius(3) }; bg.SetResourceReference(Border.BackgroundProperty, "BorderColor"); track.Children.Add(bg);
            double fill = Math.Clamp(r.Fill, 0, 100);
            var bar = new Grid(); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fill, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - fill, GridUnitType.Star) });
            if (fill > 0) bar.Children.Add(new Border { Background = Brush(color), CornerRadius = new CornerRadius(3) }); track.Children.Add(bar); target.Children.Add(track);
        }
        private LineSeries<double> Line(string name, IEnumerable<decimal> data, SKColor c, bool fill = false) => new() { Name = name, Values = data.Select(x => (double)x).ToArray(), Stroke = new SolidColorPaint(c, 3), Fill = fill ? new SolidColorPaint(new SKColor(c.Red, c.Green, c.Blue, 45)) : null, GeometrySize = 5, GeometryFill = new SolidColorPaint(c) };
        private ColumnSeries<double> Column(string name, IEnumerable<decimal> data, SKColor c) => new() { Name = name, Values = data.Select(x => (double)x).ToArray(), Fill = new SolidColorPaint(c), Stroke = null };
        private void Cartesian(LiveChartsCore.SkiaSharpView.WPF.CartesianChart chart, string[] labels, ISeries[] series, bool currency = true)
        {
            chart.TooltipTextPaint = Paint("TextColor", SKColors.Black); chart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
            chart.XAxes = new[] { new Axis { Labels = labels, MinStep = 1, LabelsPaint = AxisPaint(), SeparatorsPaint = null, TextSize = 10 } };
            chart.YAxes = new[] { new Axis { LabelsPaint = AxisPaint(), SeparatorsPaint = GridPaint(), TextSize = 10, Labeler = v => currency && Math.Abs(v) >= 1000 ? (v / 1000).ToString("0.#") + "k" : v.ToString("0") } };
            chart.Series = series; chart.Visibility = series.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        private void Pie(LiveChartsCore.SkiaSharpView.WPF.PieChart chart, IEnumerable<(string Name, decimal Value, SKColor Color)> source, StackPanel legend, bool currency)
        {
            var parts = source.ToArray(); legend.Children.Clear();
            chart.TooltipTextPaint = Paint("TextColor", SKColors.Black); chart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
            var sum = parts.Sum(x => x.Value);
            bool valid = parts.All(x => x.Value >= 0) && sum > 0;
            chart.Series = valid ? parts.Where(x => x.Value > 0).Select(x => (ISeries)new PieSeries<double> { Name = x.Name, Values = new[] { (double)x.Value }, InnerRadius = 27, Fill = new SolidColorPaint(x.Color), Stroke = null }).ToArray() : Array.Empty<ISeries>();
            chart.Visibility = valid ? Visibility.Visible : Visibility.Collapsed;
            foreach (var x in parts) Legend(legend, x.Name, (currency ? ShortMoney(x.Value) : Number(x.Value)) + (valid ? "  ·  " + Pct(x.Value, sum) : ""), x.Color);
            if (!valid) Empty(legend, "No positive distribution available.");
        }
        private static void Spark(System.Windows.Shapes.Polyline line, IEnumerable<decimal> values)
        {
            var v = values.ToArray(); var points = new PointCollection();
            if (v.Length > 1) { decimal min = v.Min(), range = v.Max() - min; for (int i = 0; i < v.Length; i++) points.Add(new Point(2 + i * 176.0 / (v.Length - 1), range == 0 ? 11 : 20 - (double)((v[i] - min) / range) * 18)); }
            line.Points = points;
        }
        private void Render()
        {
            detailRows.Clear();
            var s = snapshot!; var date = s.Summary.AsOf.Date; var days = s.Period(period); var today = s.Days.SingleOrDefault(d => d.Date.Date == date);
            chartText = ColorFor("TextColor", SKColors.Black);
            SnapshotDate.Text = $"{date:dd MMM yyyy} · {period} days · {DateTime.Now:HH:mm:ss}";
            WeekButton.IsEnabled = period != 7; MonthButton.IsEnabled = period != 30;
            KpiNet.Text = today == null ? "—" : ShortMoney(today.Net); KpiProfit.Text = today == null ? "—" : ShortMoney(today.GrossProfit); KpiBills.Text = today == null ? "—" : today.Transactions.ToString("N0");
            var lastWeek = s.Period(7); Spark(SparkNet, lastWeek.Select(d => d.Net)); Spark(SparkProfit, lastWeek.Select(d => d.GrossProfit)); Spark(SparkBills, lastWeek.Select(d => (decimal)d.Transactions));
            var prev = s.Days.FirstOrDefault(d => d.Date.Date == date.AddDays(-1)); SubNet.Text = today != null && prev != null && prev.Net > 0 ? $"{(today.Net - prev.Net) * 100 / prev.Net:+0.0;-0.0;0.0}% vs prior day" : "Net of refunds";
            SubProfit.Text = today == null ? "Net sales − batch cost" : Pct(today.GrossProfit, today.Net) + " gross margin";
            KpiProducts.Text = s.Products.Count(p => p.Active).ToString("N0"); KpiLow.Text = s.Products.Count(p => p.Low).ToString("N0");
            int Soon(DashboardExpiry x) => x.Expiry.HasValue ? (x.Expiry.Value.Date - date).Days : int.MaxValue;
            KpiExpiry.Text = s.Expiry.Count(x => Soon(x) > 0 && Soon(x) <= 7).ToString("N0");
            decimal net = days.Sum(d => d.Net), cost = days.Sum(d => d.Cost), profit = days.Sum(d => d.GrossProfit), expenses = days.Sum(d => d.Expenses), refund = days.Sum(d => d.Refunds);
            int bills = days.Sum(d => d.Transactions);
            var labels = days.Select(d => d.Date.ToString("dd/MM")).ToArray();
            Cartesian(SalesChart, labels, days.Count == 0 ? Array.Empty<ISeries>() : new ISeries[] { Line("Net sales", days.Select(d => d.Net), blue, true), Line("Gross profit", days.Select(d => d.GrossProfit), green) });
            SalesLegend.Children.Clear(); Legend(SalesLegend, "Net sales", Money(net), blue); Legend(SalesLegend, "Gross profit", Money(profit), green);
            SalesNote.Text = $"{bills:N0} completed bills  •  Avg. net per bill {(bills > 0 ? Money(net / bills) : "—")}  •  Refunds {Money(refund)}" + (days.Count != period ? "  •  Missing days" : "");
            var groups = days.Select((d, i) => (d, i)).GroupBy(x => x.i / 7).Select(g => new { Label = g.First().d.Date.ToString("dd/MM"), Revenue = g.Sum(x => x.d.Net), Cost = g.Sum(x => x.d.Cost), Profit = g.Sum(x => x.d.GrossProfit) }).ToList();
            Cartesian(FinanceChart, groups.Select(g => g.Label).ToArray(), groups.Count == 0 ? Array.Empty<ISeries>() : new ISeries[] { Column("Net revenue", groups.Select(g => g.Revenue), blue), Column("Batch cost", groups.Select(g => g.Cost), amber), Column("Gross profit", groups.Select(g => g.Profit), green) });
            FinanceLegend.Children.Clear(); Legend(FinanceLegend, "Revenue", ShortMoney(net), blue); Legend(FinanceLegend, "Cost of goods", ShortMoney(cost), amber); Legend(FinanceLegend, "Gross profit", ShortMoney(profit), green); Row(FinanceLegend, "Expenses", ShortMoney(expenses)); Row(FinanceLegend, "Operating result", Money(profit - expenses), "Before other accounting adjustments");
            FinanceNote.Text = "Refunds reduce revenue; non-restocking returns do not reverse batch cost.";
            var productById = s.Products.ToDictionary(p => p.Id);
            var productSales = s.ProductDays.Where(x => x.Date.Date >= date.AddDays(1 - period) && x.Date.Date <= date && productById.ContainsKey(x.ProductId)).GroupBy(x => x.ProductId).Select(g => new { Product = productById[g.Key], Net = g.Sum(x => x.NetSales), Qty = g.Sum(x => x.Quantity) }).ToArray();
            var palette = new[] { blue, green, purple, amber, teal, red, slate };
            var categories = productSales.GroupBy(x => x.Product.Category).Select(g => (Name: g.Key, Value: g.Sum(x => x.Net))).OrderByDescending(x => x.Value).ToArray();
            Pie(CategoryChart, categories.Select((x, i) => (x.Name, x.Value, palette[i % palette.Length])), CategoryLegend, true);
            if (productSales.Sum(x => x.Net) != net) Empty(CategoryLegend, "Warning: product totals differ from daily totals. Reconcile sales and refund records.");
            var monitored = s.Products.Where(p => p.Active || p.Physical > 0).ToList(); var restricted = monitored.Count(p => p.Restricted > 0); var low = monitored.Count(p => p.Restricted == 0 && p.Low); var healthy = monitored.Count - restricted - low;
            Pie(InventoryChart, new (string, decimal, SKColor)[] { ("Healthy", healthy, green), ("Low / empty", low, amber), ("Restricted", restricted, red) }, InventoryLegend, false);
            StockNote.Text = "Physical stock value (cost): " + Money(s.Products.Sum(p => p.StockValue)) + " • Includes restricted stock";
            decimal cash = days.Sum(d => d.CashSales - d.CashRefunds), card = days.Sum(d => d.CardSales - d.CardRefunds);
            Pie(PaymentChart, new[] { ("Cash", cash, green), ("Card", card, purple) }, PaymentLegend, true); PaymentNote.Text = "Total net collections: " + Money(cash + card);
            RackRows.Children.Clear(); foreach (var r in s.Racks.OrderBy(r => r.Status == "Restricted" ? 0 : r.Status == "Empty" ? 1 : r.Status == "Refill" ? 2 : 3).ThenBy(r => r.Fill).Take(6))
            { if (productById.TryGetValue(r.ProductId, out var p)) CapacityRow(RackRows, r, p.Name, p.Unit, r.Status == "Restricted" ? red : r.Status == "Ready" ? green : amber); }
            if (s.Racks.Count == 0) Empty(RackRows); RackNote.Text = $"{s.Racks.Count} racks  •  {s.Racks.Count(r => r.Status == "Ready")} ready  •  {s.Racks.Count(r => r.Status != "Ready" && r.Status != "Inactive")} require attention";
            var buckets = new decimal[] { s.Expiry.Count(x => Soon(x) <= 0), s.Expiry.Count(x => Soon(x) > 0 && Soon(x) <= 7), s.Expiry.Count(x => Soon(x) > 7 && Soon(x) <= 30), s.Expiry.Count(x => x.Expiry.HasValue && Soon(x) > 30) };
            Cartesian(ExpiryChart, new[] { "Expired", "1–7d", "8–30d", "30d+" }, s.Expiry.Count == 0 ? Array.Empty<ISeries>() : new ISeries[] { Column("Batches", buckets, amber) }, false);
            ExpiryRows.Children.Clear(); foreach (var x in s.Expiry.Where(x => x.Recalled || Soon(x) <= 7).OrderByDescending(x => x.Recalled).ThenBy(x => x.Expiry).Take(4))
            { if (productById.TryGetValue(x.ProductId, out var p)) Row(ExpiryRows, p.Name, x.Recalled ? "Recalled" : Soon(x) <= 0 ? "Expired" : Soon(x) + " days", x.Batch + " · " + Number(x.Quantity) + " " + p.Unit, x.Recalled || Soon(x) <= 0 ? red : amber); }
            if (ExpiryRows.Children.Count == 0) Empty(ExpiryRows, "No priority expiry batches."); ExpiryNote.Text = $"{s.Expiry.Count} monitored batches  •  {s.Expiry.Count(x => x.Recalled)} recalled";
            TopRows.Children.Clear(); int rank = 0; foreach (var x in productSales.Where(x => x.Net > 0).OrderByDescending(x => x.Net).Take(6)) Row(TopRows, $"{++rank:00}  {x.Product.Name}", Money(x.Net), Number(x.Qty) + " " + x.Product.Unit + " sold · before returns", blue); if (rank == 0) Empty(TopRows);
            SlowRows.Children.Clear(); var slow = s.Products.Where(p => p.Active && p.Usable > 0 && p.InactivitySince.HasValue && (date - p.InactivitySince.Value.Date).Days >= 14).OrderBy(p => p.InactivitySince).ToList(); foreach (var p in slow.Take(6)) { int age = (date - p.InactivitySince!.Value.Date).Days; Row(SlowRows, p.Name, age + " days", (age >= 60 ? "Dead stock candidate" : "Slow-moving candidate") + " · " + Number(p.Physical) + " " + p.Unit + " · " + ShortMoney(p.StockValue), age >= 60 ? red : amber); }
            if (slow.Count == 0) Empty(SlowRows, "No products flagged by inactivity estimate."); SlowNote.Text = "Physical value of flagged products: " + Money(slow.Sum(x => x.StockValue));
            AlertRows.Children.Clear(); foreach (var p in s.Products.Where(x => x.Restricted > 0).Take(3)) Row(AlertRows, "Restricted · " + p.Name, Number(p.Restricted) + " " + p.Unit, "Inspect stock", red); foreach (var p in s.Products.Where(x => x.Low).OrderBy(x => x.Usable).Take(3)) Row(AlertRows, "Low stock · " + p.Name, Number(p.Usable) + " " + p.Unit, "Reorder at " + Number(p.ReorderLevel), amber); if (s.Summary.PendingReviews > 0) Row(AlertRows, "Shift cash discrepancies", s.Summary.PendingReviews + " pending", "Manager review required", red); if (s.Expiry.Any(x => Soon(x) <= 0)) Row(AlertRows, "Expired batches", s.Expiry.Count(x => Soon(x) <= 0).ToString(), "Remove from sale", red); if (AlertRows.Children.Count == 0) Empty(AlertRows, "No priority alerts.");
            ControlRows.Children.Clear(); Row(ControlRows, "Supplier outstanding", Money(s.Summary.Outstanding), "Snapshot payable balance"); Row(ControlRows, "Overdue invoices", Money(s.Summary.Overdue), "Included in outstanding", red); Row(ControlRows, "Open purchase orders", s.Summary.PendingOrders.ToString()); Row(ControlRows, "Confirmed goods receipts", Money(days.Sum(d => d.Purchases)), "Selected period"); Row(ControlRows, "Supplier payments", Money(days.Sum(d => d.SupplierPaid)), "Selected period"); Row(ControlRows, "Open cashier shifts", s.Summary.OpenShifts.ToString()); Row(ControlRows, "Pending cash reviews", s.Summary.PendingReviews.ToString(), null, amber); Row(ControlRows, "Cash shortage", Money(s.Summary.Shortage), null, red); Row(ControlRows, "Cash overage", Money(s.Summary.Overage), null, amber);
            ActivityRows.Children.Clear(); foreach (var a in s.Activity) Row(ActivityRows, a.Type + " · " + a.Reference, Money(a.Amount), $"{a.Date:dd/MM HH:mm}  •  {a.Actor}  •  {a.Status}", a.Type == "Refund" ? red : blue); if (s.Activity.Count == 0) Empty(ActivityRows);
            ResizePanels();
        }
    }
}
