using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Products;
using SmartMart360.Core.Services.Business.Products;
using SmartMart360.Data.Services.Business.Products;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class ProductPriceDialog : Window
    {
        private readonly User currentUser;
        private readonly Product original;
        private readonly ProductService service = new ProductService();
        private bool ready, syncingPrices, invalidMarkup, saving;

        public ProductPriceDialog(User user, Product product, string unitSymbol, List<ProductPriceHistory> history)
        {
            currentUser = user;
            original = product;
            InitializeComponent();
            ProductText.Text = product.ProductName + "  •  " + product.Barcode + "  •  per " + unitSymbol;
            OriginalText.Text = "Reference cost: Rs. " + Number(product.ReferenceUnitCost) + "   |   Selling price: Rs. " + product.SellingPrice.ToString("N2");
            CostBox.Text = Number(product.ReferenceUnitCost);
            PriceBox.Text = Number(product.SellingPrice);
            HistoryTable.ItemsSource = history;
            HistorySummary.Text = history.Count == 0 ? "No price changes recorded since history tracking was enabled." : history.Count + " recorded change(s), newest first. Scroll horizontally for all columns.";
            ready = true;
            SyncMarkup();
            UpdatePreview();
        }

        private string Number(decimal value) { return value.ToString("0.######", CultureInfo.CurrentCulture); }
        private bool ReadNumber(TextBox box, out decimal value) { return decimal.TryParse(box.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out value); }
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
        private void Window_Closing(object? sender, CancelEventArgs e) { if (saving) e.Cancel = true; }
        private void PriceInput_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || syncingPrices) return;
            SyncMarkup();
            UpdatePreview();
        }
        private void SyncMarkup()
        {
            syncingPrices = true;
            try
            {
                invalidMarkup = false; MarkupError.Text = ""; MarkupBox.Text = "";
                bool positiveCost = ReadNumber(CostBox, out decimal cost) && cost > 0;
                MarkupBox.IsEnabled = positiveCost;
                if (positiveCost && ReadNumber(PriceBox, out decimal price) && price > 0)
                    MarkupBox.Text = Number(ProductPricingService.CalculateMarkupPercent(cost, price) ?? 0m);
            }
            catch (Exception) { MarkupBox.Text = ""; }
            finally { syncingPrices = false; }
        }
        private void Markup_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || syncingPrices) return;
            invalidMarkup = true;
            MarkupError.Text = "Enter valid non-negative markup and a positive cost, or enter selling price directly.";
            if (!ReadNumber(CostBox, out decimal cost) || !ReadNumber(MarkupBox, out decimal markup)) return;
            try
            {
                decimal price = ProductPricingService.CalculateSellingPrice(cost, markup);
                syncingPrices = true;
                PriceBox.Text = Number(price);
                invalidMarkup = false; MarkupError.Text = "";
            }
            catch (Exception) { return; }
            finally { syncingPrices = false; }
            UpdatePreview();
        }
        private void UpdatePreview()
        {
            ValidationText.Text = ""; ProfitText.Text = "";
            if (!ReadNumber(CostBox, out decimal cost) || !ReadNumber(PriceBox, out decimal price)) return;
            string error = ProductValidationService.ValidatePricing(cost, price);
            if (error != "") { ValidationText.Text = error; return; }
            decimal profit = ProductPricingService.CalculateEstimatedProfit(cost, price);
            decimal margin = ProductPricingService.CalculateMarginPercent(cost, price);
            decimal? markup = ProductPricingService.CalculateMarkupPercent(cost, price);
            ProfitText.Text = "Estimated unit profit: Rs. " + profit.ToString("N2") + "  |  Margin: " + margin.ToString("N2") + "%  |  Actual markup: " + (markup.HasValue ? markup.Value.ToString("N2") + "%" : "N/A");
            if (price < cost) ProfitText.Text += "  •  Below reference cost";
            ProfitText.SetResourceReference(TextBlock.ForegroundProperty, price < cost ? "WarningColor" : "SecondaryTextColor");
        }
        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (saving) return;
            if (invalidMarkup) { ValidationText.Text = "Correct markup or enter selling price directly."; return; }
            if (!ReadNumber(CostBox, out decimal cost) || !ReadNumber(PriceBox, out decimal price))
            { ValidationText.Text = "Enter valid cost and selling price."; return; }
            string error = ProductValidationService.ValidatePricing(cost, price);
            if (error != "") { ValidationText.Text = error; return; }
            if (cost == original.ReferenceUnitCost && price == original.SellingPrice)
            { ValidationText.Text = "No price changes to save."; return; }
            string reason = ReasonBox.Text.Trim();
            error = ProductValidationService.ValidatePriceChangeReason(reason);
            if (error != "") { ValidationText.Text = error; return; }
            saving = true; FormBody.IsEnabled = SaveButton.IsEnabled = CancelButton.IsEnabled = false;
            SaveProgress.Visibility = Visibility.Visible;
            bool changed = false;
            try
            {
                changed = await Task.Run(() => service.UpdatePrices(currentUser, original.ProductId,
                    original.ReferenceUnitCost, original.SellingPrice, cost, price, reason));
            }
            catch (InvalidOperationException ex) { ValidationText.Text = ex.Message; }
            catch (Exception) { ValidationText.Text = "Unable to save prices. Check the database and price history migration."; }
            finally
            {
                saving = false; FormBody.IsEnabled = SaveButton.IsEnabled = CancelButton.IsEnabled = true;
                SaveProgress.Visibility = Visibility.Collapsed;
            }
            if (changed) DialogResult = true;
        }
    }
}
