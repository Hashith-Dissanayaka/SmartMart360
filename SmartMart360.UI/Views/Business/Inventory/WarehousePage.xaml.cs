using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using SmartMart360.Core.Services.Business.Inventory;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Inventory;
using SmartMart360.Data.Services.Business.Inventory;

namespace SmartMart360.UI.Views.Business.Inventory
{
    public partial class WarehousePage : UserControl
    {
        private readonly User currentUser;
        private readonly string page;
        private readonly WarehouseService service = new();
        private WarehouseSnapshot? snapshot;
        private bool ready, loading, binding, saving;
        private readonly StockControlService stockControl = new();
        private bool? compactLayout;
        private string AllFilter => page == "Expiry Management" ? "All dated stock" : page == "Warehouse" ? "All products" : (page == "Stock Batches" || page == "Batch Recall") ? "All batches" : "All movements";

        public WarehousePage(User user, string pageTitle = "Warehouse")
        {
            currentUser = user;
            page = pageTitle;
            if (page != "Warehouse" && page != "Stock Batches" && page != "Stock Movements" && page != "Expiry Management" && page != "Batch Recall")
                throw new ArgumentException("Invalid inventory page.");
            InitializeComponent();
            PageTitle.Text = page;
            ProductsGrid.Visibility = page == "Warehouse" ? Visibility.Visible : Visibility.Collapsed;
            BatchesGrid.Visibility = page == "Stock Batches" || page == "Expiry Management" || page == "Batch Recall" ? Visibility.Visible : Visibility.Collapsed;
            MovementsGrid.Visibility = page == "Stock Movements" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "Warehouse")
            {
                PageSubtitle.Text = "Monitor actual warehouse balances in each product's base unit.";
                TableTitle.Text = "Product stock overview";
            }
            else if (page == "Stock Batches")
            {
                PageSubtitle.Text = "Trace confirmed goods receipts, batch balances and expiry dates.";
                TableTitle.Text = "Received stock batches";
            }
            else if (page == "Stock Movements")
            {
                PageSubtitle.Text = "Review the recorded inventory movement audit trail.";
                TableTitle.Text = "Stock movement history";
            }
            else if (page == "Batch Recall")
            {
                PageSubtitle.Text = "Quarantine suspect batches, inspect recall history and dispose of confirmed unsafe stock.";
                TableTitle.Text = "Batch recall register";
            }
            else
            {
                PageSubtitle.Text = "Identify expired, expiring and missing-expiry stock before it reaches the sales floor.";
                TableTitle.Text = "Warehouse expiry monitoring";
            }
            ConfigureWorkspace();
            SetFilters(page == "Expiry Management" ? "Needs attention" : AllFilter);
            ready = true;
        }


        private void ConfigureWorkspace()
        {
            DateFilter.ItemsSource = new[] { "All dates", "Today", "Last 7 days", "Last 30 days" };
            DateFilter.SelectedIndex = 0;
            DateFilterPanel.Visibility = page == "Stock Movements" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "Warehouse")
            {
                PageGlyph.Text = "\uE7B8";
                OverviewTitle.Text = "Warehouse stock position";
                InspectorHeading.Text = "Product stock inspector";
            }
            else if (page == "Stock Batches")
            {
                PageGlyph.Text = "\uE7B8";
                OverviewTitle.Text = "Batch availability";
                InspectorHeading.Text = "Batch traceability";
            }
            else if (page == "Stock Movements")
            {
                PageGlyph.Text = "\uE81C";
                OverviewTitle.Text = "Movement activity";
                InspectorHeading.Text = "Movement audit details";
            }
            else if (page == "Batch Recall")
            {
                PageGlyph.Text = "\uE7BA";
                OverviewTitle.Text = "Batch recall overview";
                InspectorHeading.Text = "Recall and control history";
            }
            else
            {
                PageGlyph.Text = "\uE823";
                OverviewTitle.Text = "Expiry risk overview";
                InspectorHeading.Text = "Expiry risk details";
                // Bring urgent information to the front; hide redundant initial/stock status fields on this view only.
                string[] order = { "Product", "Expiry status", "Expiry date", "Days left", "Warehouse qty", "Unit", "Batch ID", "Supplier batch", "Supplier", "GRN", "Received", "Initial qty", "Stock status" };
                for (int i = 0; i < order.Length; i++)
                {
                    var column = BatchesGrid.Columns.First(col => (string)col.Header == order[i]);
                    column.DisplayIndex = i;
                    if (order[i] == "Initial qty" || order[i] == "Stock status") column.Visibility = Visibility.Collapsed;
                }
            }
            if (page == "Expiry Management") PageGlyph.SetResourceReference(TextBlock.ForegroundProperty, "WarningColor");
            if (page == "Stock Movements") MetricValue3.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryColor");
            else if (page != "Stock Batches") MetricValue4.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
        }

        private void Workspace_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateLayoutMode(e.NewSize.Width);
        }

        private void UpdateLayoutMode(double width)
        {
            if (!ready || width <= 0) return;
            bool compact = width < 1050;
            // At narrow widths, place the inspector below the grid instead of squeezing the columns.
            if (compactLayout == compact) return;
            compactLayout = compact;
            InspectorGap.Width = new GridLength(compact ? 0 : 12);
            InspectorColumn.Width = new GridLength(compact ? 0 : 300);
            InspectorRow.Height = new GridLength(compact ? 165 : 0);
            Grid.SetColumn(Inspector, compact ? 0 : 2);
            Grid.SetRow(Inspector, compact ? 1 : 0);
            Grid.SetColumnSpan(Inspector, compact ? 3 : 1);
            Inspector.Margin = compact ? new Thickness(0, 10, 0, 0) : new Thickness(0);
        }

        private void SetFilters(string preferred)
        {
            string[] options;
            if (page == "Warehouse") options = new[] { AllFilter, "In stock", "Low stock", "Out of stock", "Restricted", "Contains restricted stock", "Inactive" };
            else if (page == "Batch Recall") options = new[] { AllFilter, "Recalled", "Not recalled" };
            else if (page == "Stock Batches") options = new[] { AllFilter, "Recalled", "In stock", "Depleted", "In date", "Expiring soon", "Expires today", "Expired", "Missing expiry", "No expiry" };
            else if (page == "Expiry Management") options = new[] { AllFilter, "Needs attention", "Expiring soon", "Expires today", "Expired", "Missing expiry", "In date" };
            else
            {
                var types = new List<string> { AllFilter };
                if (snapshot != null) types.AddRange(snapshot.Movements.Select(m => m.MovementType).Distinct().OrderBy(m => m));
                options = types.ToArray();
            }
            FilterBox.ItemsSource = options;
            FilterBox.SelectedItem = options.Contains(preferred) ? preferred : AllFilter;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateLayoutMode(Workspace.ActualWidth);
            await ReloadAsync();
        }
        private async void Refresh_Click(object sender, RoutedEventArgs e) => await ReloadAsync();

        private async Task ReloadAsync()
        {
            if (!ready || loading || saving) return;
            loading = true;
            RefreshButton.IsEnabled = false;
            EmptyText.Text = "Loading warehouse records…";
            EmptyText.Visibility = Visibility.Visible;
            FooterText.Text = "Reading current stock balances…";
            ProductsGrid.ItemsSource = null; BatchesGrid.ItemsSource = null; MovementsGrid.ItemsSource = null;
            snapshot = null;
            ShowMetrics();
            ShowOverview();
            ShowSelection();
            CountText.Text = "Loading…";
            try
            {
                var data = await Task.Run(() => service.Load(currentUser, page == "Stock Movements"));
                if (!IsLoaded) return;
                snapshot = data;
                string filter = FilterBox.SelectedItem as string ?? AllFilter;
                binding = true;
                try { SetFilters(filter); }
                finally { binding = false; }
                ShowMetrics();
                ShowOverview();
                FooterText.Text = $"Snapshot date: {data.AsOfDate:dd/MM/yyyy}  •  Warehouse balances only; rack stock is not included. Refresh after new receipts or transfers.";
                loading = false;
                ApplyFilters();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                snapshot = null;
                ShowMetrics();
                ShowOverview();
                CountText.Text = "Unavailable";
                EmptyText.Text = "Unable to load records. Click Refresh to try again.";
                EmptyText.Visibility = Visibility.Visible;
                FooterText.Text = ex is InvalidOperationException ? "Unable to load inventory. Check account access and database configuration." : "Database read failed. Check your connection and GRN migration 009 and stock control migration 013.";
            }
            finally { loading = false; RefreshButton.IsEnabled = true; }
        }

        private void ShowMetrics()
        {
            var products = snapshot?.Products ?? new List<WarehouseProduct>();
            var batches = snapshot?.Batches ?? new List<WarehouseBatch>();
            var movements = snapshot?.Movements ?? new List<WarehouseMovement>();
            if (page == "Warehouse")
                SetMetrics("Catalog products", products.Count, "In stock", products.Count(p => p.Status == "In stock"), "Low stock", products.Count(p => p.Status == "Low stock"), "Out / restricted", products.Count(p => p.Status == "Out of stock" || p.Status == "Restricted"));
            else if (page == "Stock Batches")
                SetMetrics("Recorded batches", batches.Count, "With stock", batches.Count(b => b.Quantity > 0), "Expiring soon", batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "Expiring soon"), "Depleted", batches.Count(b => b.Quantity == 0));
            else if (page == "Batch Recall")
                SetMetrics("Recorded batches", batches.Count, "Not recalled", batches.Count(b => !b.IsRecalled), "Recalled with stock", batches.Count(b => b.IsRecalled && b.Quantity > 0), "Recalled total", batches.Count(b => b.IsRecalled));
            else if (page == "Expiry Management")
                SetMetrics("Dated / tracked batches", batches.Count(b => b.Quantity > 0 && b.ExpiryStatus != "No expiry"), "In date", batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "In date"), "Next 30 days", batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "Expiring soon"), "Expired / due / missing", batches.Count(b => b.Quantity > 0 && b.IsExpiryRestricted));
            else
                SetMetrics("Total movements", movements.Count, "Receipts", movements.Count(m => m.MovementType == "Receipt"), "Other movements", movements.Count(m => m.MovementType != "Receipt"), "Distinct batches", movements.Select(m => m.BatchId).Distinct().Count());
        }

        private void ShowOverview()
        {
            OverviewBar.Value = 0;
            if (snapshot == null)
            {
                SnapshotText.Text = "Not loaded";
                OverviewNote.Text = "No current snapshot available.";
                return;
            }
            SnapshotText.Text = snapshot.AsOfDate.ToString("dd MMM yyyy");
            int numerator, denominator;
            if (page == "Warehouse")
            {
                denominator = snapshot.Products.Count(p => p.IsActive);
                numerator = snapshot.Products.Count(p => p.Status == "In stock");
                int inactive = snapshot.Products.Count(p => !p.IsActive);
                int restricted = snapshot.Products.Count(p => p.RestrictedQuantity > 0);
                OverviewNote.Text = $"{numerator:N0} of {denominator:N0} active products in stock above minimum  •  {inactive:N0} inactive  •  {restricted:N0} contain restricted stock";
                OverviewBar.SetResourceReference(Control.ForegroundProperty, "SuccessColor");
            }
            else if (page == "Stock Batches")
            {
                denominator = snapshot.Batches.Count;
                numerator = snapshot.Batches.Count(b => b.Quantity > 0);
                int restricted = snapshot.Batches.Count(b => b.Quantity > 0 && b.IsRestricted);
                OverviewNote.Text = $"{numerator:N0} of {denominator:N0} batches retain warehouse stock  •  {restricted:N0} restricted batches";
                OverviewBar.SetResourceReference(Control.ForegroundProperty, "PrimaryColor");
            }
            else if (page == "Batch Recall")
            {
                denominator = snapshot.Batches.Count;
                numerator = snapshot.Batches.Count(b => b.IsRecalled);
                OverviewNote.Text = $"{numerator:N0} of {denominator:N0} batches recalled  •  recall preserves physical stock until disposal.";
                OverviewBar.SetResourceReference(Control.ForegroundProperty, "DangerColor");
            }
            else if (page == "Expiry Management")
            {
                denominator = snapshot.Batches.Count(b => b.Quantity > 0 && b.ExpiryStatus != "No expiry");
                numerator = snapshot.Batches.Count(b => b.Quantity > 0 && (b.IsExpiryRestricted || b.ExpiryStatus == "Expiring soon"));
                int expired = snapshot.Batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "Expired");
                int due = snapshot.Batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "Expires today");
                int missing = snapshot.Batches.Count(b => b.Quantity > 0 && b.ExpiryStatus == "Missing expiry");
                OverviewNote.Text = $"{numerator:N0} of {denominator:N0} tracked batches need attention  •  {expired:N0} expired  •  {due:N0} due today  •  {missing:N0} missing date";
                OverviewBar.SetResourceReference(Control.ForegroundProperty, "WarningColor");
            }
            else
            {
                denominator = snapshot.Movements.Count;
                numerator = snapshot.Movements.Count(m => m.MovementType == "Receipt");
                int today = snapshot.Movements.Count(m => m.CreatedAt.Date == snapshot.AsOfDate.Date);
                OverviewNote.Text = $"{numerator:N0} of {denominator:N0} movements are receipts  •  {today:N0} movements today";
                OverviewBar.SetResourceReference(Control.ForegroundProperty, "PrimaryColor");
            }
            OverviewBar.Value = denominator == 0 ? 0 : 100.0 * numerator / denominator;
        }

        private bool MatchesMovementDate(DateTime date)
        {
            if (snapshot == null) return false;
            DateTime today = snapshot.AsOfDate.Date;
            string choice = DateFilter.SelectedItem as string ?? "All dates";
            if (choice == "Today") return date.Date == today;
            if (choice == "Last 7 days") return date.Date >= today.AddDays(-6) && date.Date <= today;
            if (choice == "Last 30 days") return date.Date >= today.AddDays(-29) && date.Date <= today;
            return true;
        }

        private static int ExpiryPriority(WarehouseBatch b)
        {
            if (b.ExpiryStatus == "Expired") return 0;
            if (b.ExpiryStatus == "Expires today") return 1;
            if (b.ExpiryStatus == "Missing expiry") return 2;
            if (b.ExpiryStatus == "Expiring soon") return 3;
            return 4;
        }

        private void SetMetrics(string a, int x, string b, int y, string c, int z, string d, int w)
        {
            MetricLabel1.Text = a; MetricLabel2.Text = b; MetricLabel3.Text = c; MetricLabel4.Text = d;
            MetricValue1.Text = snapshot == null ? "—" : x.ToString("N0");
            MetricValue2.Text = snapshot == null ? "—" : y.ToString("N0");
            MetricValue3.Text = snapshot == null ? "—" : z.ToString("N0");
            MetricValue4.Text = snapshot == null ? "—" : w.ToString("N0");
        }

        private static bool Matches(string search, params string[] fields)
        {
            if (search.Length == 0) return true;
            foreach (string field in fields)
                if (field.Contains(search, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void Filter_Changed(object sender, RoutedEventArgs e) => ApplyFilters();
        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            binding = true;
            try { SearchBox.Clear(); FilterBox.SelectedItem = AllFilter; DateFilter.SelectedIndex = 0; }
            finally { binding = false; }
            ApplyFilters();
        }

        private void ApplyFilters()
        {
            if (!ready || loading || binding || saving || snapshot == null) return;
            string filter = FilterBox.SelectedItem as string ?? AllFilter;
            string search = SearchBox.Text.Trim();
            int count, total;
            binding = true;
            try
            {
                if (page == "Warehouse")
                {
                    var rows = snapshot.Products.Where(p => Matches(search, p.ProductName, p.Barcode, p.Unit, p.Status) &&
                        (filter == AllFilter || (filter == "Contains restricted stock" ? p.RestrictedQuantity > 0 : p.Status == filter))).ToList();
                    ProductsGrid.ItemsSource = rows; count = rows.Count; total = snapshot.Products.Count;
                }
                else if (page == "Stock Movements")
                {
                    var rows = snapshot.Movements.Where(m => Matches(search, m.ProductName, m.Barcode, m.BatchLabel, m.Reference, m.RecordedBy, m.MovementType) &&
                        (filter == AllFilter || m.MovementType == filter) && MatchesMovementDate(m.CreatedAt)).ToList();
                    MovementsGrid.ItemsSource = rows; count = rows.Count; total = snapshot.Movements.Count;
                }
                else
                {
                    var source = snapshot.Batches.AsEnumerable();
                    if (page == "Expiry Management") source = source.Where(b => b.Quantity > 0 && b.ExpiryStatus != "No expiry");
                    var all = source.ToList();
                    var rows = all.Where(b => Matches(search, b.ProductName, b.Barcode, b.BatchLabel, b.SupplierBatch, b.GrnNumber, b.Supplier) &&
                        (filter == AllFilter || (filter == "Needs attention" ? b.IsExpiryRestricted || b.ExpiryStatus == "Expiring soon" : b.ExpiryStatus == filter || b.StockStatus == filter || b.RecallStatus == filter))).ToList();
                    if (page == "Batch Recall") rows = rows.OrderByDescending(b => b.IsRecalled).ThenBy(b => b.ProductName).ThenBy(b => b.BatchId).ToList();
                    if (page == "Expiry Management") rows = rows.OrderBy(ExpiryPriority).ThenBy(b => b.ExpiryDate ?? DateTime.MaxValue).ThenBy(b => b.ProductName).ToList();
                    BatchesGrid.ItemsSource = rows; count = rows.Count; total = all.Count;
                }
                ProductsGrid.SelectedItem = null; BatchesGrid.SelectedItem = null; MovementsGrid.SelectedItem = null;
                CountText.Text = $"{count:N0} of {total:N0} records";
                EmptyText.Text = total == 0 ? (page == "Expiry Management" ? "No dated or expiry-tracked warehouse stock." : "No inventory records yet.") : "No records match the current search and filter.";
                EmptyText.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            finally { binding = false; }
            ShowSelection();
        }

        private void Row_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ready && !binding) ShowSelection();
        }

        private static string QuantityText(decimal quantity, string unit) => $"{quantity:0.###} {unit}";

        private void ShowSelection()
        {
            var details = new List<KeyValuePair<string, string>>();
            var related = new List<KeyValuePair<string, string>>();
            void Add(string key, string value) => details.Add(new KeyValuePair<string, string>(key, value));
            RelatedPanel.Visibility = Visibility.Collapsed;
            ControlPanel.Visibility = Visibility.Collapsed;
            SelectionTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextColor");
            if (ProductsGrid.SelectedItem is WarehouseProduct p)
            {
                SelectionTitle.Text = p.ProductName;
                SelectionDetails.Text = p.Status + "  •  " + p.ProductStatus;
                if (p.Status == "Out of stock" || p.Status == "Restricted") SelectionTitle.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                else if (p.Status == "Low stock") SelectionTitle.SetResourceReference(TextBlock.ForegroundProperty, "WarningColor");
                Add("Product ID / barcode", p.ProductId + " / " + p.Barcode);
                Add("Physical warehouse quantity", QuantityText(p.Quantity, p.Unit));
                Add("Usable quantity", QuantityText(p.InDateQuantity, p.Unit));
                Add("Restricted quantity", QuantityText(p.RestrictedQuantity, p.Unit));
                Add("Minimum stock level", QuantityText(p.Minimum, p.Unit));
                Add("Shortfall to minimum (usable)", QuantityText(Math.Max(0m, p.Minimum - p.InDateQuantity), p.Unit));
                Add("Batches holding stock", p.BatchCount.ToString("N0"));
                var batches = snapshot?.Batches.Where(b => b.ProductId == p.ProductId && b.Quantity > 0)
                    .OrderBy(b => b.ExpiryDate ?? DateTime.MaxValue).ThenBy(b => b.BatchId).ToList() ?? new List<WarehouseBatch>();
                foreach (var b in batches.Take(5))
                    related.Add(new KeyValuePair<string, string>(b.BatchLabel + "  •  " + QuantityText(b.Quantity, b.Unit), b.ExpiryStatus + "  |  " + b.ExpiryDisplay + "  |  " + b.SupplierBatch));
                RelatedHeading.Text = "Batches holding warehouse stock";
                RelatedNote.Text = batches.Count == 0 ? "No batches holding stock." : $"Showing {Math.Min(5, batches.Count)} of {batches.Count}. Open Stock Batches and search this product for all records.";
                RelatedPanel.Visibility = Visibility.Visible;
            }
            else if (BatchesGrid.SelectedItem is WarehouseBatch b)
            {
                SelectionTitle.Text = b.ProductName;
                SelectionDetails.Text = b.BatchLabel + "  •  " + b.RecallStatus + "  •  " + b.ExpiryStatus;
                if (b.IsRestricted) SelectionTitle.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                else if (b.ExpiryStatus == "Expiring soon") SelectionTitle.SetResourceReference(TextBlock.ForegroundProperty, "WarningColor");
                if (page == "Expiry Management")
                {
                    Add("Expiry date", b.ExpiryDisplay);
                    Add("Days until expiry", b.DaysDisplay);
                    Add("Expiry restriction", b.IsExpiryRestricted ? "Restricted by expiry rule" : "Not restricted by expiry rule");
                }
                Add("Warehouse balance", QuantityText(b.Quantity, b.Unit));
                Add("Original accepted quantity", QuantityText(b.InitialQuantity, b.Unit));
                Add("Stock status", b.StockStatus);
                Add("Recall status", b.RecallStatus);
                var events = snapshot?.ControlEvents.Where(ev => ev.BatchId == b.BatchId).ToList() ?? new List<StockControlEvent>();
                foreach (var ev in events)
                    related.Add(new KeyValuePair<string, string>($"{ev.Action} • {ev.CreatedAt:dd/MM/yyyy HH:mm}", $"{ev.Before:0.###} → {ev.After:0.###} {b.Unit} | {ev.RecordedBy} | {ev.Reason}"));
                RelatedHeading.Text = "Stock control audit history";
                RelatedNote.Text = events.Count == 0 ? "No control actions recorded." : $"{events.Count} recorded action(s).";
                RelatedPanel.Visibility = Visibility.Visible;
                if (!loading && !saving && StockControlRules.CanWrite(currentUser.Role)) ConfigureControl(b);
                Add("Supplier", b.Supplier);
                Add("Supplier batch number", b.SupplierBatch);
                Add("Goods received note", b.GrnNumber);
                Add("Received date", b.ReceivedDate.ToString("dd/MM/yyyy"));
                if (page != "Expiry Management")
                {
                    Add("Expiry date", b.ExpiryDisplay);
                    Add("Days until expiry", b.DaysDisplay);
                }
                Add("Product status / barcode", (b.IsActive ? "Active" : "Inactive") + " / " + b.Barcode);
            }
            else if (MovementsGrid.SelectedItem is WarehouseMovement m)
            {
                SelectionTitle.Text = m.ProductName;
                SelectionDetails.Text = m.MovementType + "  •  Movement #" + m.MovementId;
                Add("Recorded quantity", QuantityText(m.Quantity, m.Unit));
                Add("Batch", m.BatchLabel);
                Add("Reference", m.Reference);
                Add("Recorded by", m.RecordedBy);
                Add("Recorded at", m.CreatedAt.ToString("dd/MM/yyyy HH:mm:ss"));
                Add("Product barcode", m.Barcode);
                var batch = snapshot?.Batches.FirstOrDefault(b => b.BatchId == m.BatchId);
                if (batch != null)
                {
                    RelatedHeading.Text = "Related batch (current snapshot)";
                    related.Add(new KeyValuePair<string, string>("Supplier / GRN", batch.Supplier + " / " + batch.GrnNumber));
                    related.Add(new KeyValuePair<string, string>("Current warehouse balance", QuantityText(batch.Quantity, batch.Unit)));
                    related.Add(new KeyValuePair<string, string>("Expiry", batch.ExpiryDisplay + "  •  " + batch.ExpiryStatus));
                    RelatedNote.Text = "Current balance is not the historical balance at the time of this movement.";
                    RelatedPanel.Visibility = Visibility.Visible;
                }
            }
            else
            {
                SelectionTitle.Text = "No row selected";
                SelectionDetails.Text = "Select a record to inspect its details. Managers can apply controlled actions from batch views.";
            }
            DetailRows.ItemsSource = details;
            RelatedRows.ItemsSource = related;
            InspectorScroll.ScrollToTop();
        }
        private void ConfigureControl(WarehouseBatch batch)
        {
            ControlPanel.Visibility = Visibility.Visible;
            var actions = new List<string> { batch.IsRecalled ? "Release recall" : "Recall" };
            if (batch.Quantity > 0)
            {
                actions.Add("Damaged disposal");
                actions.Add("Count decrease");
                if (batch.IsExpiryRestricted) actions.Add("Expired disposal");
                if (batch.IsRecalled) actions.Add("Recall disposal");
            }
            if (!batch.IsRestricted && batch.IsActive) actions.Add("Count increase");
            ControlAction.ItemsSource = actions;
            ControlAction.SelectedIndex = 0;
            ControlQuantityLabel.Text = "Quantity (" + batch.Unit + ")";
            ControlQuantity.Clear();
            ControlReason.Clear();
            ApplyControlButton.IsEnabled = true;
            UpdateControlHint();
        }

        private void ControlAction_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ready) UpdateControlHint();
        }

        private void UpdateControlHint()
        {
            string action = ControlAction.SelectedItem as string ?? "";
            bool recall = StockControlRules.IsRecallAction(action);
            ControlQuantityPanel.Visibility = recall ? Visibility.Collapsed : Visibility.Visible;
            ControlHint.Text = action == "Recall" ? "Restricts the entire batch without changing physical stock."
                : action == "Release recall" ? "Only release after clearance. Expiry restrictions remain in force."
                : action == "Count increase" ? "Only correct a prior count decrease; new receipts must use GRN."
                : action == "Expired disposal" ? "Only dispose of expiry-restricted goods that have actually been removed."
                : "Records a permanent warehouse quantity decrease. Verify physical stock first.";
        }

        private async void ApplyControl_Click(object sender, RoutedEventArgs e)
        {
            if (saving || loading || BatchesGrid.SelectedItem is not WarehouseBatch batch || !StockControlRules.CanWrite(currentUser.Role)) return;
            string action = ControlAction.SelectedItem as string ?? "";
            string reason = ControlReason.Text.Trim();
            decimal amount = 0;
            if (reason.Length == 0) { MessageBox.Show("Enter a reason.", "Stock control", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!StockControlRules.IsRecallAction(action) && (!decimal.TryParse(ControlQuantity.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out amount) || amount <= 0))
            { MessageBox.Show("Enter a valid positive quantity.", "Stock control", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            string description = $"{action}\n{batch.ProductName} • {batch.BatchLabel}\nCurrent warehouse balance: {batch.Quantity:0.###} {batch.Unit}\n";
            if (!StockControlRules.IsRecallAction(action)) description += $"Quantity: {amount:0.###} {batch.Unit}\n";
            description += $"Reason: {reason}\n\nApply this recorded action?";
            if (MessageBox.Show(description, "Confirm stock action", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            saving = true;
            ApplyControlButton.IsEnabled = false;
            RefreshButton.IsEnabled = false;
            BatchesGrid.IsEnabled = false;
            ControlPanel.IsEnabled = false;
            try
            {
                await Task.Run(() => stockControl.Apply(currentUser, batch.BatchId, batch.LastControlEventId, batch.Quantity, action, amount, reason));
                if (IsLoaded) MessageBox.Show("Stock action recorded successfully.", "Stock control", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                if (IsLoaded) MessageBox.Show(ex is InvalidOperationException ? ex.Message : "Stock action could not be confirmed. Refresh the audit history before retrying.", "Stock control", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                saving = false;
                ControlPanel.IsEnabled = true;
                BatchesGrid.IsEnabled = true;
                ApplyControlButton.IsEnabled = true;
                RefreshButton.IsEnabled = true;
            }
            if (IsLoaded) await ReloadAsync();
        }
    }
}
