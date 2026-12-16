using System;
using System.Collections.Generic;
using System.Globalization;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Linq;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Sales;
using SmartMart360.Core.Services.Business.Sales;
using SmartMart360.Data.Services.Business.Sales;
using SmartMart360.UI.Views.Dialogs;
namespace SmartMart360.UI.Views.Business.Sales
{
    public partial class PosPage : UserControl
    {
        private readonly User user;
        private readonly bool history;
        private readonly string initialPage;
        private readonly PosService service = new();
        private List<PosProduct> products = new();
        private int cataloguePage;
        private const int CataloguePageSize = 48;
        private readonly List<PosLine> cart = new();
        private SaleReceipt? lastReceipt;
        private string? pendingNumber;
        private int? heldRevision;
        private bool analyticsOpen, historyOpen;
        private int imageRevision;
        private readonly SemaphoreSlim imageGate = new(1, 1);
        private PosAnalytics? analyticsSnapshot;
        private SKColor lastChartText;
        private bool themeQueued;
        private PosShift? shift;
        private bool shiftVerified;
        private bool BillingAllowed => shiftVerified && shift != null && !shift.PendingReview;
        private bool uncertain, ready, busy, loaded;
        private Window? fullScreenWindow;
        public PosPage(User currentUser, string pageTitle)
        {
            user = currentUser; initialPage = pageTitle; history = pageTitle == "Sales History" || pageTitle == "Returns & Refunds" || pageTitle == "Cashier Shifts"; InitializeComponent();
            BillingPanel.Visibility = history ? Visibility.Collapsed : Visibility.Visible; HistoryScroll.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
            TitleText.Text = history ? pageTitle : "POS  /  Checkout"; Subtitle.Text = history ? "Review completed transactions and reprint receipts." : "Scan, add and complete customer purchases.";
            CashierText.Text = user.FullName + " · " + user.Role; DiscountBox.IsEnabled = PosRules.CanDiscount(user.Role); MethodBox.SelectedIndex = 0; FromDate.SelectedDate = DateTime.Today.AddDays(-6); ToDate.SelectedDate = DateTime.Today; RefundButton.Visibility = HistoryRefundButton.Visibility = user.Role == "Manager" ? Visibility.Visible : Visibility.Collapsed; PercentButton.IsEnabled = PosRules.CanDiscount(user.Role); DiscountHint.Text = PosRules.CanDiscount(user.Role) ? "Enter amount or use %." : "Manager only · sign in as Manager for discounts."; FullScreenButton.Visibility = history ? Visibility.Collapsed : Visibility.Visible; BillHistoryButton.Visibility = history ? Visibility.Collapsed : Visibility.Visible; ready = true; ApplyShiftGate(); UpdatePaymentMethodStyle(); LayoutUpdated += (_, __) => CheckChartTheme();
        }
        private void Page_Loaded(object sender, RoutedEventArgs e) { if (loaded) return; loaded = true; Refresh(); if (!history) { BindCart(); SearchBox.Focus(); Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded && fullScreenWindow == null) Run(EnterFullScreen); })); } else if (initialPage == "Cashier Shifts") Run(ShowShift); else if (initialPage == "Returns & Refunds" && user.Role == "Manager") Run(ShowRefund); else if (initialPage == "Returns & Refunds") Message("A Manager must process refunds. Your sales history is available below."); }
        private void Message(string text, bool error = false) { Notice.Text = text; Notice.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerColor" : "TextColor"); PaymentNotice.Text = text; PaymentNotice.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerColor" : "SecondaryTextColor"); }
        private void Run(Action action) { if (busy) return; try { action(); } catch (Exception e) { Message(e.Message, true); } }
        private void Refresh() { Run(() => { RefreshShift(); if (!history && !BillingAllowed && !uncertain) return; if (analyticsOpen) { RenderAnalytics(); return; } if (history || historyOpen) { var rows = service.History(user, FromDate.SelectedDate ?? throw new ArgumentException("Select start date."), ToDate.SelectedDate ?? throw new ArgumentException("Select end date.")); HistoryGrid.ItemsSource = rows; HistorySummary.Text = $"{rows.Count:N0} shown · displayed total LKR {rows.Sum(x => x.Total):N2}"; Message("Sales history loaded."); } else { products = service.LoadProducts(user); Filter(); Message("Catalogue refreshed. Checkout verifies current stock and price again."); } }); }
        private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
        private void Filter() { if (!ready || history) return; string term = SearchBox.Text.Trim(); var rows = products.Where(p => (InStockOnly.IsChecked != true || p.Available > 0) && (p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList(); int pages = Math.Max(1, (rows.Count + CataloguePageSize - 1) / CataloguePageSize); cataloguePage = Math.Max(0, Math.Min(cataloguePage, pages - 1)); var cards = rows.Skip(cataloguePage * CataloguePageSize).Take(CataloguePageSize).Select(p => new ProductTile(p)).ToList(); ProductGrid.ItemsSource = cards; LoadThumbnails(cards, ++imageRevision); CatalogueCount.Text = $"{rows.Count:N0} products"; CataloguePage.Text = $"{cataloguePage + 1}/{pages}"; EmptyProducts.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed; }
        public sealed class ProductTile : INotifyPropertyChanged
        {
            public PosProduct Product { get; }
            public string Name => Product.Name;
            public string Barcode => Product.Barcode;
            public string Unit => Product.Unit;
            public decimal Price => Product.Price;
            public decimal Available => Product.Available;
            public BitmapSource? Thumbnail { get; private set; }
            public Visibility Placeholder => Thumbnail == null ? Visibility.Visible : Visibility.Collapsed;
            public ProductTile(PosProduct p) { Product = p; }
            public event PropertyChangedEventHandler? PropertyChanged;
            public void SetImage(BitmapSource? image) { Thumbnail = image; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Placeholder))); }
        }
        private async void LoadThumbnails(List<ProductTile> cards, int revision)
        {
            if (cards.Count == 0) return;
            await Task.Delay(120);
            if (revision != imageRevision || !IsLoaded) return;
            await imageGate.WaitAsync();
            try
            {
                if (revision != imageRevision || !IsLoaded) return;
                var ids = cards.Select(x => x.Product.ProductId).ToArray();
                var images = await Task.Run(() => {
                    var result = new Dictionary<int, BitmapSource>();
                    foreach (var p in service.LoadProductImages(user, ids))
                    {
                        try { using var stream = new MemoryStream(p.Value); var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 240; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze(); result[p.Key] = bitmap; } catch (Exception) {/* Bad image: retain placeholder. */}
                    }
                    return result;
                });
                if (revision != imageRevision || !IsLoaded) return;
                foreach (var tile in cards) if (images.TryGetValue(tile.Product.ProductId, out var image)) tile.SetImage(image);
            }
            catch (Exception) {/* Images are optional; do not interrupt billing. */}
            finally { imageGate.Release(); }
        }
        private void Search_Changed(object sender, TextChangedEventArgs e) { cataloguePage = 0; Filter(); }
        private void Filter_Changed(object sender, RoutedEventArgs e) { cataloguePage = 0; Filter(); }
        private void SearchClear_Click(object sender, RoutedEventArgs e) { SearchBox.Clear(); SearchBox.Focus(); }
        private void PreviousProducts_Click(object sender, RoutedEventArgs e) { cataloguePage--; Filter(); }
        private void NextProducts_Click(object sender, RoutedEventArgs e) { cataloguePage++; Filter(); }
        private void TileAdd_Click(object sender, RoutedEventArgs e) => Run(() => { if (sender is Button b && b.Tag is ProductTile tile) Add(tile.Product, 1); });
        private void PlusLine_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || !BillingAllowed || sender is not Button b || b.Tag is not PosLine l) return; var p = products.FirstOrDefault(x => x.ProductId == l.ProductId) ?? throw new ArgumentException("Product unavailable."); Add(p, 1); });
        private void MinusLine_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || !BillingAllowed || sender is not Button b || b.Tag is not PosLine l) return; if (l.Quantity <= 1) cart.Remove(l); else { decimal q = l.Quantity - 1; PosRules.LineTotal(q, l.Price, l.AllowsDecimal); l.Quantity = q; } BindCart(); });
        private void RemoveLine_Click(object sender, RoutedEventArgs e) { if (!uncertain && BillingAllowed && sender is Button b && b.Tag is PosLine l) { cart.Remove(l); BindCart(); } }
        private static decimal Read(string text, string label) { if (!decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out decimal value)) throw new ArgumentException("Enter valid " + label + "."); return value; }
        private void Search_KeyDown(object sender, KeyEventArgs e) { if (e.Key != Key.Enter || uncertain) return; e.Handled = true; Run(() => { string term = SearchBox.Text.Trim(); if (term.Length == 0) return; var exact = products.Where(x => string.Equals(x.Barcode, term, StringComparison.OrdinalIgnoreCase)).ToList(); if (exact.Count == 1) Add(exact[0], 1); else if (exact.Count > 1) throw new InvalidOperationException("Multiple barcode matches. Select product manually."); else { var matches = products.Where(p => (InStockOnly.IsChecked != true || p.Available > 0) && (p.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || p.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase))).Take(2).ToList(); if (matches.Count == 1) Add(matches[0], 1); else Message(matches.Count == 0 ? "Product not found." : "Select a matching product card.", true); } }); }
        private void Add(PosProduct p, decimal qty)
        {
            if (uncertain) return; RequireBilling(); if (!PosRules.ValidQuantity(qty, p.AllowsDecimal)) throw new ArgumentException("Enter a positive quantity in the product's base unit.");
            var line = cart.FirstOrDefault(x => x.ProductId == p.ProductId); decimal next = (line?.Quantity ?? 0) + qty;
            if (next > p.Available) throw new ArgumentException("Insufficient usable rack stock. Ask Stock Keeper to replenish this product."); PosRules.LineTotal(next, p.Price, p.AllowsDecimal);
            if (line != null) { if (line.Price != p.Price || line.Unit != p.Unit || line.AllowsDecimal != p.AllowsDecimal) throw new InvalidOperationException("Product price or unit changed. Remove the line and add again."); line.Quantity = next; }
            else { if (cart.Count >= 200) throw new ArgumentException("Maximum 200 different products per bill."); cart.Add(new PosLine { ProductId = p.ProductId, Name = p.Name, Barcode = p.Barcode, Unit = p.Unit, Price = p.Price, Quantity = qty, AllowsDecimal = p.AllowsDecimal }); }
            BindCart(); Message(p.Name + " added."); SearchBox.Clear(); SearchBox.Focus();
        }
        private void BindCart() { var selected = CartGrid.SelectedItem as PosLine; CartGrid.ItemsSource = null; CartGrid.ItemsSource = cart.ToList(); if (selected != null && cart.Contains(selected)) CartGrid.SelectedItem = selected; CartCount.Text = $"{cart.Count} lines"; HoldButton.IsEnabled = !uncertain && BillingAllowed && cart.Count > 0; EmptyCart.Visibility = cart.Count == 0 ? Visibility.Visible : Visibility.Collapsed; Totals(); }
        private void QuantityLine_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || !BillingAllowed || sender is not Button b || b.Tag is not PosLine l) return; var p = products.FirstOrDefault(x => x.ProductId == l.ProductId) ?? throw new ArgumentException("Product unavailable. Remove line."); string? raw = PosOperationsDialog.Ask(Window.GetWindow(this), "Quantity · " + l.Name, $"Quantity ({l.Unit}) · available {p.Available:0.###}", l.Quantity.ToString("0.###", CultureInfo.CurrentCulture)); if (raw == null) return; decimal q = Read(raw, "quantity"); if (q > p.Available) throw new ArgumentException("Not enough rack stock."); PosRules.LineTotal(q, l.Price, l.AllowsDecimal); l.Quantity = q; BindCart(); Message("Quantity updated."); });
        private void Remove_Click(object sender, RoutedEventArgs e) { if (!uncertain && BillingAllowed && CartGrid.SelectedItem is PosLine l) { cart.Remove(l); BindCart(); } }
        private void Clear_Click(object sender, RoutedEventArgs e) { if (!uncertain && BillingAllowed && cart.Count > 0 && MessageBox.Show(heldRevision.HasValue ? "Clear this workspace? The saved held bill remains in Recall." : "Clear current bill?", "POS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) ResetBill(); }
        private void ResetBill() { cart.Clear(); pendingNumber = null; heldRevision = null; uncertain = false; SetLock(false); ClosePayment(); DiscountBox.Text = "0"; MethodBox.SelectedIndex = 0; PaidBox.Clear(); ReferenceBox.Clear(); BindCart(); }
        private string Method => (MethodBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cash";
        private decimal Discount => string.IsNullOrWhiteSpace(DiscountBox.Text) ? 0 : Read(DiscountBox.Text, "discount");
        private decimal Net() => PosRules.Net(cart.Sum(x => x.Total), Discount, user.Role);
        private void UpdatePaymentMethodStyle() { CashMethodButton.Style = (Style)FindResource(Method == "Cash" ? "PosPrimary" : "PosCompact"); CardMethodButton.Style = (Style)FindResource(Method == "Card" ? "PosPrimary" : "PosCompact"); }
        private void CashMethod_Click(object sender, RoutedEventArgs e) { if (!uncertain) { MethodBox.SelectedIndex = 0; PaidBox.Focus(); PaidBox.SelectAll(); } }
        private void CardMethod_Click(object sender, RoutedEventArgs e) { if (!uncertain) { MethodBox.SelectedIndex = 1; ReferenceBox.Focus(); } }
        private void Totals_Changed(object sender, TextChangedEventArgs e) => Totals();
        private void Method_Changed(object sender, SelectionChangedEventArgs e) { if (!ready) return; UpdatePaymentMethodStyle(); ReferencePanel.Visibility = Method == "Card" ? Visibility.Visible : Visibility.Collapsed; CashTools.Visibility = Method == "Cash" ? Visibility.Visible : Visibility.Collapsed; PaidBox.Clear(); ReferenceBox.Clear(); if (Method == "Card" && cart.Count > 0) Run(() => PaidBox.Text = Net().ToString("F2", CultureInfo.CurrentCulture)); Totals(); }
        private void Totals()
        {
            if (!ready || history) return;
            ChangePieces.ItemsSource = null; ChangeHint.Text = ""; OpenPaymentButton.IsEnabled = false; CheckoutButton.IsEnabled = uncertain && !busy;
            try
            {
                decimal subtotal = cart.Sum(x => x.Total); SubtotalText.Text = subtotal.ToString("N2");
                if (cart.Count == 0) { if (DiscountBox.Text != "0") DiscountBox.Text = "0"; TotalText.Text = PaymentTotalText.Text = "0.00"; OpenPaymentButton.Content = "Charge · F9"; ChangeText.Text = "—"; ChangeHint.Text = "Add products to start billing."; SetTenderSuggestions(0); return; }
                decimal net = Net(); TotalText.Text = PaymentTotalText.Text = net.ToString("N2"); OpenPaymentButton.Content = $"Charge LKR {net:N2} · F9"; OpenPaymentButton.IsEnabled = !busy && !uncertain && BillingAllowed; if (shift == null) OpenPaymentButton.Content = "Open shift to charge"; else if (shift.PendingReview) OpenPaymentButton.Content = "Awaiting Manager review";
                SetTenderSuggestions(net);
                decimal paid = string.IsNullOrWhiteSpace(PaidBox.Text) ? 0 : Read(PaidBox.Text, "payment");
                if (!PosRules.ValidMoney(paid)) throw new ArgumentException("Enter a valid payment amount.");
                ChangeText.Text = Method == "Card" && paid > net ? "Card overpayment" : paid >= net ? $"LKR {paid - net:N2}" : $"Due {net - paid:N2}";
                ChangeText.SetResourceReference(TextBlock.ForegroundProperty, paid >= net && (Method == "Cash" || paid == net) ? "SuccessColor" : "DangerColor");
                if (Method == "Cash" && paid >= net) { ChangePieces.ItemsSource = PosRules.ChangeOptions(paid - net).Select((p, i) => new CashOption(i + 1, p.Select(x => new CashPiece(x.Denomination, x.Count)).ToArray())).ToArray(); ChangeHint.Text = paid == net ? "Exact cash · no change" : "Choose any ONE exact option · verify drawer availability" + ((paid - net) % 1 != 0 ? " · cent coins may be unavailable." : "."); }
                else ChangeHint.Text = Method == "Card" ? "Card amount must equal total. Approved terminal reference required." : "Collect the remaining amount.";
                bool validPayment = paid >= net && (Method == "Cash" || (Method == "Card" && paid == net && !string.IsNullOrWhiteSpace(ReferenceBox.Text)));
                CheckoutButton.IsEnabled = !busy && (uncertain || (BillingAllowed && validPayment));
            }
            catch (Exception ex) { if (!OpenPaymentButton.IsEnabled) { TotalText.Text = PaymentTotalText.Text = cart.Count == 0 ? "0.00" : "Invalid"; OpenPaymentButton.Content = "Charge · F9"; SetTenderSuggestions(0); } ChangeText.Text = "—"; ChangeHint.Text = ex.Message; CheckoutButton.IsEnabled = uncertain && !busy; }
        }
        public sealed class CashOption
        {
            public string Title { get; }
            public CashPiece[] Pieces { get; }
            public CashOption(int number, CashPiece[] pieces) { Title = number == 1 ? "Option 1 · Standard" : "Option " + number + " · Alternative"; Pieces = pieces; }
        }
        public sealed class CashPiece
        {
            public bool IsCoin { get; }
            public string Kind { get; }
            public string Label { get; }
            public CashPiece(decimal d, decimal count) { IsCoin = d < 20; Kind = d < 1 ? "CENT COIN" : IsCoin ? "COIN" : "NOTE"; Label = d >= 1 ? $"Rs. {d:N0} × {count:N0}" : $"{d * 100:0}¢ × {count:N0}"; }
        }
        private void SetTenderSuggestions(decimal net) { var seen = new HashSet<decimal>(); foreach (var b in new[] { Tender100, Tender500, Tender1000 }) { decimal step = Read(b.Tag.ToString()!, "tender step"), amount = net <= 0 ? 0 : decimal.Ceiling(net / step) * step; bool show = net > 0 && amount > net && PosRules.ValidMoney(amount) && seen.Add(amount); b.Content = amount.ToString("N0", CultureInfo.CurrentCulture); b.IsEnabled = show; b.Visibility = show ? Visibility.Visible : Visibility.Collapsed; } }
        private void SuggestedCash_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || Method != "Cash" || cart.Count == 0 || sender is not Button b) return; decimal step = Read(b.Tag.ToString()!, "tender step"); decimal amount = decimal.Ceiling(Net() / step) * step; if (!PosRules.ValidMoney(amount)) throw new ArgumentException("Amount exceeds limit."); PaidBox.Text = amount.ToString("F2", CultureInfo.CurrentCulture); });
        private void ClearCash_Click(object sender, RoutedEventArgs e) { if (!uncertain) { PaidBox.Clear(); ReferenceBox.Clear(); } }
        private void Exact_Click(object sender, RoutedEventArgs e) => Run(() => { if (!uncertain && cart.Count > 0) PaidBox.Text = Net().ToString("F2", CultureInfo.CurrentCulture); });
        private void SetLock(bool locked) { ProductPanel.IsEnabled = !locked; CartPanel.IsEnabled = !locked; PaymentPanel.IsEnabled = !locked; DiscountBox.IsEnabled = !locked && PosRules.CanDiscount(user.Role); RefreshButton.IsEnabled = BillHistoryButton.IsEnabled = !locked; ShiftButton.IsEnabled = AnalyticsButton.IsEnabled = !locked; PercentButton.IsEnabled = !locked && PosRules.CanDiscount(user.Role); CheckoutButton.Content = locked ? "Retry same checkout" : "Confirm payment & complete · F9"; BackPaymentButton.IsEnabled = !locked; }
        private bool PaymentOpen => PaymentOverlay.Visibility == Visibility.Visible;
        private void OpenPayment_Click(object sender, RoutedEventArgs e) => OpenPayment();
        private void OpenPayment()
        {
            if (!ready || history || analyticsOpen || busy || uncertain || PaymentOpen || cart.Count == 0 || !BillingAllowed) return;
            Run(() => { RefreshShift(); if (shift == null || shift.PendingReview) { Message(shift == null ? "Open a shift first." : "Cash count submitted. Await Manager review.", true); return; } decimal total = Net(); PaymentOverlay.Visibility = Visibility.Visible; Workspace.IsEnabled = false; PaymentNotice.Text = "Confirm the amount received."; PaymentNotice.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor"); if (Method == "Card") PaidBox.Text = total.ToString("F2", CultureInfo.CurrentCulture); Totals(); if (Method == "Card") ReferenceBox.Focus(); else { PaidBox.Focus(); PaidBox.SelectAll(); } });
        }
        private void ClosePayment() { PaymentOverlay.Visibility = Visibility.Collapsed; ApplyShiftGate(); }
        private void BackPayment_Click(object sender, RoutedEventArgs e) => BackPayment();
        private void BackPayment()
        {
            if (!PaymentOpen || busy || uncertain) return;
            if ((!string.IsNullOrWhiteSpace(PaidBox.Text) && PaidBox.Text.Trim() != "0" && PaidBox.Text.Trim() != "0.00") || !string.IsNullOrWhiteSpace(ReferenceBox.Text))
                if (MessageBox.Show("Return to the bill and clear the entered payment? If money was collected or a card payment approved, resolve it before leaving checkout.", "Back to bill", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            PaidBox.Clear(); ReferenceBox.Clear(); ClosePayment(); Totals(); SearchBox.Focus();
        }
        private void Checkout_Click(object sender, RoutedEventArgs e) => Checkout();
        private void Checkout()
        {
            if (!ready || history || analyticsOpen || busy || cart.Count == 0 || !PaymentOpen) return;
            if (!uncertain) { try { RefreshShift(); if (shift == null || shift.PendingReview) { Message(shift == null ? "Open a shift first." : "Cash count submitted. Await Manager review.", true); return; } } catch (Exception ex) { Message(ex.Message, true); return; } }
            SaleReceipt? receipt = null;
            try
            {
                decimal total = Net(), paid = Read(PaidBox.Text, "payment"), discount = Discount; string method = Method, reference = ReferenceBox.Text; decimal change = PosRules.Change(total, method, paid, reference);
                // The explicit Confirm payment & complete button is the final confirmation.
                pendingNumber ??= "POS-" + Guid.NewGuid().ToString("N"); busy = true; CheckoutButton.IsEnabled = false;
                receipt = service.Checkout(user, pendingNumber, cart, discount, method, paid, reference, heldRevision);
            }
            catch (CheckoutUncertainException e) { uncertain = true; SetLock(true); Message(e.Message, true); }
            catch (Exception e) { if (!uncertain && !heldRevision.HasValue) pendingNumber = null; Message(e.Message, true); }
            finally { busy = false; Totals(); }
            if (receipt == null) return;
            // A saved sale must never be retried just because preview/printing failed.
            lastReceipt = receipt; LastReceiptButton.IsEnabled = true; ResetBill(); Refresh(); Message("Sale saved: " + receipt.Number); Run(() => ShowReceipt(receipt, true));
        }
        private void ShowReceipt(SaleReceipt receipt, bool newSale = false) { var w = new SaleReceiptDialog(receipt, newSale); var owner = Window.GetWindow(this); if (owner != null) w.Owner = owner; w.ShowDialog(); if (newSale) SearchBox.Focus(); }
        private void LastReceipt_Click(object sender, RoutedEventArgs e) { if (lastReceipt != null) Run(() => ShowReceipt(lastReceipt)); }
        private void BillHistory_Click(object sender, RoutedEventArgs e) => Run(() => {
            if (history || uncertain || busy || PaymentOpen || !BillingAllowed) return;
            if (historyOpen) { historyOpen = false; HistoryScroll.Visibility = Visibility.Collapsed; BillingPanel.Visibility = Visibility.Visible; TitleText.Text = "POS / Checkout"; BillHistoryLabel.Text = "Bill history"; SearchBox.Focus(); return; }
            var rows = service.History(user, FromDate.SelectedDate ?? DateTime.Today.AddDays(-6), ToDate.SelectedDate ?? DateTime.Today);
            historyOpen = true; analyticsOpen = false; AnalyticsScroll.Visibility = BillingPanel.Visibility = Visibility.Collapsed; HistoryScroll.Visibility = Visibility.Visible; HistoryGrid.ItemsSource = rows; HistorySummary.Text = $"{rows.Count:N0} shown · displayed total LKR {rows.Sum(x => x.Total):N2}"; TitleText.Text = "Bill history"; BillHistoryLabel.Text = "Back to bill"; Message("Bill history · current cart preserved.");
        });
        private void HistoryReceipt_Click(object sender, RoutedEventArgs e) => OpenHistory();
        private void History_DoubleClick(object sender, MouseButtonEventArgs e) => OpenHistory();
        private void OpenHistory() => Run(() => { if (HistoryGrid.SelectedItem is not SaleReceipt receipt) throw new ArgumentException("Select a receipt."); ShowReceipt(service.GetReceipt(user, receipt.Number)); });
        private void Page_KeyDown(object sender, KeyEventArgs e)
        {
            if (!ready || history) return;
            if (e.Key == Key.F11 && !PaymentOpen && !uncertain) { Run(ToggleFullScreen); e.Handled = true; return; }
            if (e.Key == Key.Escape && !PaymentOpen && !uncertain && fullScreenWindow != null) { fullScreenWindow.Close(); e.Handled = true; return; }
            if (!BillingAllowed && !PaymentOpen && !uncertain) { if (e.Key == Key.F4 || e.Key == Key.F6 || e.Key == Key.F7 || e.Key == Key.F2 || e.Key == Key.F9) e.Handled = true; return; }
            if (e.Key == Key.F7 && !PaymentOpen && !uncertain) { BillHistory_Click(sender, e); e.Handled = true; return; }
            if (analyticsOpen || historyOpen) return;
            if (PaymentOpen) { if (e.Key == Key.Escape) { BackPayment(); e.Handled = true; } else if (e.Key == Key.F9) { if (CheckoutButton.IsEnabled) Checkout(); e.Handled = true; } return; }
            if (e.Key == Key.F4 && !uncertain) { Hold_Click(sender, e); e.Handled = true; return; }
            if (e.Key == Key.F6 && !uncertain) { Recall_Click(sender, e); e.Handled = true; return; }
            if (e.Key == Key.F2 && !uncertain) { SearchBox.Focus(); e.Handled = true; } else if (e.Key == Key.F9) { OpenPayment(); e.Handled = true; }
        }
        private void FullScreen_Click(object sender, RoutedEventArgs e) => Run(ToggleFullScreen);
        private void ToggleFullScreen() { if (PaymentOpen || uncertain || busy) return; if (fullScreenWindow != null) fullScreenWindow.Close(); else EnterFullScreen(); }
        private void EnterFullScreen()
        {
            if (history || fullScreenWindow != null || PaymentOpen || uncertain || busy) return;
            var owner = Window.GetWindow(this); if (owner == null) return;
            if (owner.FindName("MainContent") is not ContentControl host || !ReferenceEquals(host.Content, this)) { Message("Full screen unavailable: POS is not hosted by MainContent.", true); return; }
            var w = new Window { Title = "SmartMart360 · Cashier terminal", Owner = owner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowState = WindowState.Maximized, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            w.SetResourceReference(Window.BackgroundProperty, "BackgroundColor"); w.SetResourceReference(Window.ForegroundProperty, "TextColor");
            w.Closing += (_, e) => { if (busy || uncertain || PaymentOpen) { e.Cancel = true; Message("Finish or resolve checkout before leaving full screen.", true); } };
            host.Content = null; fullScreenWindow = w; FullScreenButton.Content = "Exit full screen · F11";
            try { w.Content = this; w.Loaded += (_, __) => FocusBilling(); w.ShowDialog(); }
            finally { w.Content = null; fullScreenWindow = null; FullScreenButton.Content = "Full screen · F11"; host.Content = this; Dispatcher.BeginInvoke(new Action(FocusBilling)); }
        }
        private void FocusBilling() { if (history || PaymentOpen) return; if (BillingAllowed) SearchBox.Focus(); else if (ShiftGate.Visibility == Visibility.Visible) GateOpenButton.Focus(); }
        private void RequireBilling() { if (!BillingAllowed) throw new InvalidOperationException("Open a cashier shift and enter the opening cash before billing."); }
        private void ApplyShiftGate()
        {
            if (!ready) return;
            bool locked = !history && !BillingAllowed && !uncertain && !PaymentOpen;
            ShiftGate.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
            Workspace.IsEnabled = !PaymentOpen && !locked;
            GateTitle.Text = !shiftVerified ? "Shift status unavailable" : shift?.PendingReview == true ? "Awaiting Manager approval" : "Open your cashier shift";
            GateDetail.Text = !shiftVerified ? "Shift status could not be verified. Check the database connection and retry." : shift?.PendingReview == true ? "Your cash count is locked. Ask a Manager to approve it, then refresh and open a new shift." : "Enter the physically counted opening cash before scanning products, creating bills or taking payments.";
            GateOpenButton.Content = shift?.PendingReview == true ? "View shift status" : "Open shift";
            if (locked && IsLoaded) GateOpenButton.Focus();
        }
        private void RefreshShift()
        {
            try { shift = service.CurrentShift(user); shiftVerified = true; }
            catch { shift = null; shiftVerified = false; ShiftText.Text = "SHIFT STATUS UNAVAILABLE"; ApplyShiftGate(); Totals(); throw; }
            ShiftButton.Content = shift == null ? (user.Role == "Manager" ? "Shift / review" : "Open shift") : shift.PendingReview ? "Review pending" : "Shift / cash";
            ShiftText.Text = shift == null ? "SHIFT CLOSED — open shift to sell" : shift.PendingReview ? "SHIFT #" + shift.Id + " · AWAITING MANAGER REVIEW" : "SHIFT #" + shift.Id + " OPEN · " + shift.Opened.ToString("HH:mm");
            ApplyShiftGate(); Totals();
        }
        private void GateOpen_Click(object sender, RoutedEventArgs e) => Run(ShowShift);
        private void GateRefresh_Click(object sender, RoutedEventArgs e) { Refresh(); FocusBilling(); }
        private void GateExit_Click(object sender, RoutedEventArgs e) { if (fullScreenWindow != null) fullScreenWindow.Close(); else Message("Use the sidebar to leave POS."); }
        private void Shift_Click(object sender, RoutedEventArgs e) => Run(ShowShift);
        private void ShowShift() { if (uncertain) return; if (!history && BillingAllowed && cart.Count > 0) { Message("Hold or finish the current bill before changing shift.", true); return; } PosOperationsDialog.ShowShift(Window.GetWindow(this), user, service); Refresh(); FocusBilling(); }
        private void Hold_Click(object sender, RoutedEventArgs e) => Run(() => {
            if (uncertain) return; RequireBilling(); if (cart.Count == 0) { Message("Add products before holding a bill.", true); return; }
            if ((!string.IsNullOrWhiteSpace(PaidBox.Text) && Read(PaidBox.Text, "payment") != 0) || !string.IsNullOrWhiteSpace(ReferenceBox.Text)) throw new ArgumentException("Clear payment fields before holding an unpaid bill. Do not hold a received payment.");
            var label = "Bill " + DateTime.Now.ToString("HH:mm:ss");
            pendingNumber ??= "POS-" + Guid.NewGuid().ToString("N"); var saved = service.Hold(user, pendingNumber, label, cart, Discount, heldRevision); ResetBill(); Message("Held bill saved: " + saved.Label + ". Stock is not reserved.");
        });
        private void Recall_Click(object sender, RoutedEventArgs e) => Run(() => {
            if (uncertain) return; RequireBilling(); if (cart.Count > 0) throw new ArgumentException("Hold or clear current bill before recalling another.");
            var held = PosOperationsDialog.PickHeld(Window.GetWindow(this), user, service); if (held == null) return; products = service.LoadProducts(user); Filter(); cart.Clear(); cart.AddRange(held.Lines); pendingNumber = held.Number; heldRevision = held.Revision; DiscountBox.Text = held.Discount.ToString("F2", CultureInfo.CurrentCulture); PaidBox.Clear(); ReferenceBox.Clear(); BindCart();
            var changed = cart.Any(l => !products.Any(p => p.ProductId == l.ProductId && p.Price == l.Price && p.Unit == l.Unit && p.AllowsDecimal == l.AllowsDecimal && p.Available >= l.Quantity)); Message(changed ? "Held bill recalled; some prices or quantities changed. Remove and re-add affected lines before checkout." : "Held bill recalled. Stock and price will be verified again.", changed);
        });
        private void Percent_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || !BillingAllowed || !PosRules.CanDiscount(user.Role)) return; string? raw = PosOperationsDialog.Ask(Window.GetWindow(this), "Percentage discount", "Discount percent (0–99.99)", "5"); if (raw == null) return; DiscountBox.Text = PosRules.PercentageDiscount(cart.Sum(x => x.Total), Read(raw, "discount percentage")).ToString("F2", CultureInfo.CurrentCulture); });
        private void QuickCash_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || Method != "Cash" || cart.Count == 0 || sender is not Button b) return; decimal old = string.IsNullOrWhiteSpace(PaidBox.Text) ? 0 : Read(PaidBox.Text, "payment"); decimal value = old + Read(b.Tag.ToString()!, "note"); if (!PosRules.ValidMoney(old) || !PosRules.ValidMoney(value)) throw new ArgumentException("Invalid cash amount."); PaidBox.Text = value.ToString("F2", CultureInfo.CurrentCulture); });
        private void Refund_Click(object sender, RoutedEventArgs e) => Run(ShowRefund);
        private void ShowRefund() { if (uncertain || user.Role != "Manager") return; RefreshShift(); if (!BillingAllowed) throw new InvalidOperationException("Open a shift before refunding."); if (!history && cart.Count > 0) throw new ArgumentException("Hold or clear the current bill before a refund."); PosOperationsDialog.ShowRefund(Window.GetWindow(this), user, service, (HistoryGrid.SelectedItem as SaleReceipt)?.Number ?? ""); Refresh(); }
        private SolidColorPaint Paint(string key, SKColor fallback) { var brush = TryFindResource(key) as SolidColorBrush; return new SolidColorPaint(brush == null ? fallback : new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A)); }
        private void Analytics_Click(object sender, RoutedEventArgs e) => Run(() => { if (uncertain || (!history && !BillingAllowed)) return; if (!analyticsOpen) { RenderAnalytics(); historyOpen = false; BillHistoryLabel.Text = "Bill history"; TitleText.Text = history ? initialPage : "POS / Checkout"; analyticsOpen = true; BillingPanel.Visibility = HistoryScroll.Visibility = Visibility.Collapsed; AnalyticsScroll.Visibility = Visibility.Visible; } else { analyticsOpen = false; AnalyticsScroll.Visibility = Visibility.Collapsed; BillingPanel.Visibility = history ? Visibility.Collapsed : Visibility.Visible; HistoryScroll.Visibility = history ? Visibility.Visible : Visibility.Collapsed; } });
        private void CheckChartTheme() { if (!analyticsOpen || analyticsSnapshot == null || themeQueued) return; var brush = TryFindResource("TextColor") as SolidColorBrush; var color = brush == null ? SKColors.Black : new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A); if (color.Equals(lastChartText)) return; themeQueued = true; Dispatcher.BeginInvoke(new Action(() => { themeQueued = false; if (analyticsOpen && analyticsSnapshot != null) DrawAnalytics(analyticsSnapshot); })); }
        private void RenderAnalytics() { analyticsSnapshot = service.Analytics(user, DateTime.Today); DrawAnalytics(analyticsSnapshot); }
        private void DrawAnalytics(PosAnalytics a)
        {
            var brush = TryFindResource("TextColor") as SolidColorBrush; lastChartText = brush == null ? SKColors.Black : new SKColor(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A); RevenueKpi.Text = "LKR " + (a.Cash + a.Card).ToString("N2"); RefundKpi.Text = "LKR " + a.Refunds.ToString("N2"); BillsKpi.Text = a.Bills.ToString("N0"); MixText.Text = $"Cash LKR {a.Cash:N2} · Card LKR {a.Card:N2} · Net receipts LKR {a.Cash + a.Card - a.Refunds:N2}";
            PulseChart.TooltipTextPaint = Paint("TextColor", SKColors.Black); PulseChart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White); TenderChart.TooltipTextPaint = Paint("TextColor", SKColors.Black); TenderChart.TooltipBackgroundPaint = Paint("CardColor", SKColors.White);
            PulseChart.XAxes = new[] { new Axis { Labels = Enumerable.Range(0, 24).Select(x => x.ToString("00") + ":00").ToArray(), LabelsPaint = Paint("SecondaryTextColor", SKColors.Gray), MinStep = 3 } }; PulseChart.YAxes = new[] { new Axis { MinLimit = 0, LabelsPaint = Paint("SecondaryTextColor", SKColors.Gray) } };
            PulseChart.Series = new ISeries[] { new LineSeries<double> { Name = "Sales", Values = a.HourlyRevenue.Select(x => (double)x).ToArray(), Stroke = new SolidColorPaint(new SKColor(20, 184, 166), 3), Fill = new SolidColorPaint(new SKColor(20, 184, 166, 50)), GeometrySize = 5 }, new LineSeries<double> { Name = "Refunds", Values = a.HourlyRefunds.Select(x => (double)x).ToArray(), Stroke = new SolidColorPaint(new SKColor(244, 63, 94), 2), Fill = null, GeometrySize = 5 } };
            TenderChart.Series = new[] { ("Cash", a.Cash, new SKColor(20, 184, 166)), ("Card", a.Card, new SKColor(99, 102, 241)) }.Where(x => x.Item2 > 0).Select(x => (ISeries)new PieSeries<double> { Name = x.Item1, Values = new[] { (double)x.Item2 }, InnerRadius = 50, Fill = new SolidColorPaint(x.Item3) }).ToArray();
        }
    }
}
