using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Products;
using SmartMart360.Core.Services.Business.Products;
using SmartMart360.Data.Services.Business.Products;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class ProductDialog : Window
    {
        private readonly User currentUser;
        private readonly Product product;
        private readonly List<ProductPurchaseUnit> purchaseUnits;
        private readonly List<ProductLookup> units;
        private readonly ProductService service = new ProductService();
        private readonly bool readOnly;
        private bool ready, saving, syncingPrices, invalidMarkup;
        private byte[]? imageBytes;
        private readonly DispatcherTimer barcodeTimer = new DispatcherTimer();
        private int barcodeVersion;
        private bool barcodeAvailable, barcodeCheckRunning, dialogClosed;
        private readonly DispatcherTimer nameWarningTimer = new DispatcherTimer();
        private int nameWarningVersion;
        private bool nameWarningCheckRunning;

        // This display class keeps database IDs and readable unit names together.
        private class PurchaseRow
        {
            public ProductPurchaseUnit Unit { get; set; } = new ProductPurchaseUnit();
            public string Name { get; set; } = "";
            public string Factor { get; set; } = "";
            public string Cost { get; set; } = "";
            public string Status { get; set; } = "";
        }

        public ProductDialog(User user, Product item, List<ProductPurchaseUnit> configurations,
            List<ProductLookup> categories, List<ProductLookup> brands, List<ProductLookup> allUnits, bool viewOnly)
        {
            currentUser = user; product = item; purchaseUnits = configurations; units = allUnits;
            readOnly = viewOnly || !service.CanManageProducts(user);
            InitializeComponent();
            bool existing = product.ProductId > 0;
            Heading.Text = readOnly ? "Product details" : existing ? "Edit product" : "Add product";
            if (existing && !readOnly) SaveButton.Content = "Update product";
            Subtitle.Text = existing ? "Product #" + product.ProductId + (product.IsActive ? "  •  Active" : "  •  Inactive") : "Register a product without adding stock.";
            CategoryBox.ItemsSource = Choices(categories, product.CategoryId, false);
            List<ProductLookup> brandChoices = Choices(brands, product.BrandId ?? 0, true);
            // A new product starts with no explicit brand choice. ID -1 is UI-only.
            if (!existing && !readOnly)
                brandChoices.Insert(0, new ProductLookup { Id = -1, Name = "Select brand...", IsActive = true });
            BrandBox.ItemsSource = brandChoices;
            BaseUnitBox.ItemsSource = Choices(units, product.BaseUnitId, false);
            PurchaseUnitBox.ItemsSource = units;
            CategoryBox.SelectedValue = product.CategoryId;
            if (!existing && !readOnly)
                BrandBox.SelectedValue = -1;
            else
                BrandBox.SelectedValue = product.BrandId ?? 0;
            BaseUnitBox.SelectedValue = product.BaseUnitId;
            NameBox.Text = product.ProductName; BarcodeBox.Text = product.Barcode; DescriptionBox.Text = product.Description ?? "";
            MinimumBox.Text = Number(product.MinimumStockLevel); ReferenceCostBox.Text = Number(product.ReferenceUnitCost);
            SellingBox.Text = existing ? Number(product.SellingPrice) : ""; ExpiryBox.IsChecked = product.TracksExpiry;
            imageBytes = product.ProductImage; ShowImage();
            if (existing)
            {
                BaseUnitBox.IsEnabled = false; ExpiryBox.IsEnabled = false; LockNote.Visibility = Visibility.Visible;
                AuditText.Text = "Created: " + product.CreatedAt.ToString("yyyy-MM-dd HH:mm") + "    Updated: " + product.UpdatedAt.ToString("yyyy-MM-dd HH:mm");
            }
            if (!service.CanViewCosts(user)) { CostPanel.Visibility = PurchaseSection.Visibility = MarkupPanel.Visibility = ProfitText.Visibility = Visibility.Collapsed; }
            if (readOnly)
            {
                NameBox.IsReadOnly = BarcodeBox.IsReadOnly = DescriptionBox.IsReadOnly = MinimumBox.IsReadOnly = ReferenceCostBox.IsReadOnly = SellingBox.IsReadOnly = true;
                CategoryBox.IsEnabled = BrandBox.IsEnabled = BaseUnitBox.IsEnabled = ExpiryBox.IsEnabled = false;
                ImageActions.Visibility = PurchaseEditor.Visibility = UseCostButton.Visibility = MarkupPanel.Visibility = SaveButton.Visibility = LockNote.Visibility = Visibility.Collapsed;
                CancelButton.Content = "Close";
            }
            if (existing && !readOnly) PriceReasonPanel.Visibility = Visibility.Visible;
            barcodeTimer.Interval = TimeSpan.FromMilliseconds(500);
            barcodeTimer.Tick += BarcodeTimer_Tick;
            ready = true; RefreshPurchaseRows(); ClearEditor(); SyncMarkup(); UpdatePreview();
            nameWarningTimer.Interval = TimeSpan.FromMilliseconds(500);
            nameWarningTimer.Tick += NameWarningTimer_Tick;
            if (!readOnly)
            {
                StartBarcodeCheck();
                StartNameWarningCheck();
            }
        }

        private List<ProductLookup> Choices(List<ProductLookup> source, int selected, bool optional)
        {
            List<ProductLookup> result = new List<ProductLookup>();
            if (optional) result.Add(new ProductLookup { Id = 0, Name = "Unbranded", IsActive = true });
            foreach (ProductLookup item in source)
            {
                if (item.IsActive || item.Id == selected || readOnly) result.Add(item);
            }
            return result;
        }
        private string Number(decimal value) { return value.ToString("0.######", CultureInfo.CurrentCulture); }
        private bool ReadNumber(TextBox box, out decimal value) { return decimal.TryParse(box.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out value); }
        private ProductLookup? SelectedBase() { return BaseUnitBox.SelectedItem as ProductLookup; }
        private ProductLookup? FindUnit(int id)
        {
            foreach (ProductLookup unit in units) if (unit.Id == id) return unit;
            return null;
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (Owner != null) { Width = Math.Min(Width, Math.Max(MinWidth, Owner.ActualWidth - 32)); Height = Math.Min(Height, Math.Max(MinHeight, Owner.ActualHeight - 28)); }
            if (SystemParameters.ClientAreaAnimation)
            {
                Duration duration = new Duration(TimeSpan.FromMilliseconds(220));
                DialogCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, duration));
            }
        }
        private void Window_Closing(object? sender, CancelEventArgs e) { if (saving) e.Cancel = true; }
        protected override void OnClosed(EventArgs e)
        {
            dialogClosed = true;
            barcodeVersion++;
            barcodeTimer.Stop();
            barcodeTimer.Tick -= BarcodeTimer_Tick;
            nameWarningVersion++;
            nameWarningTimer.Stop();
            nameWarningTimer.Tick -= NameWarningTimer_Tick;
            base.OnClosed(e);
        }

        private void Barcode_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready || readOnly || saving) return;
            StartBarcodeCheck();
            UpdatePreview();
        }

        private void RetryBarcode_Click(object sender, RoutedEventArgs e)
        {
            if (ready && !readOnly && !saving) StartBarcodeCheck();
        }

        private void SetBarcodeStatus(string message, bool error, bool retry = false)
        {
            BarcodeStatus.Text = message;
            BarcodeStatus.Visibility = Visibility.Visible;
            string color = "SecondaryTextColor";
            if (error) color = "DangerColor";
            else if (barcodeAvailable) color = "SuccessColor";
            BarcodeStatus.SetResourceReference(TextBlock.ForegroundProperty, color);
            if (error) BarcodeBox.SetResourceReference(Control.BorderBrushProperty, "DangerColor");
            else BarcodeBox.ClearValue(Control.BorderBrushProperty);
            RetryBarcodeButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
            RefreshBarcodeSaveState();
        }

        private void RefreshBarcodeSaveState()
        {
            SaveButton.IsEnabled = !readOnly && !saving && barcodeAvailable;
        }

        private void StartBarcodeCheck()
        {
            barcodeTimer.Stop();
            barcodeVersion++;
            barcodeAvailable = false;
            string barcode = BarcodeBox.Text.Trim();
            if (barcode.Length == 0 || barcode.Length > 80)
            {
                SetBarcodeStatus("Enter a barcode of up to 80 characters.", true);
                return;
            }
            SetBarcodeStatus("Checking barcode...", false);
            barcodeTimer.Start();
        }

        private async void BarcodeTimer_Tick(object? sender, EventArgs e)
        {
            barcodeTimer.Stop();
            if (dialogClosed || readOnly || saving) return;
            // Keep at most one database check in flight. A newer value is checked next.
            if (barcodeCheckRunning)
            {
                barcodeTimer.Start();
                return;
            }
            string barcode = BarcodeBox.Text.Trim();
            int version = barcodeVersion;
            barcodeCheckRunning = true;
            try
            {
                bool exists = await Task.Run(() => service.ProductBarcodeExists(currentUser, barcode, product.ProductId));
                if (dialogClosed || version != barcodeVersion) return;
                barcodeAvailable = !exists;
                if (exists) SetBarcodeStatus("This barcode is already registered. Check inactive products too.", true);
                else SetBarcodeStatus("Barcode available.", false);
            }
            catch (Exception)
            {
                if (dialogClosed || version != barcodeVersion) return;
                barcodeAvailable = false;
                SetBarcodeStatus("Unable to check barcode. Check the connection or sign in again, then retry.", true, true);
            }
            finally { barcodeCheckRunning = false; }
        }

        private void NameOrBrand_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || readOnly || saving) return;
            StartNameWarningCheck();
            UpdatePreview();
        }

        private bool HasSelectedBrand()
        {
            return BrandBox.SelectedItem is ProductLookup brand && brand.Id >= 0;
        }

        private void StartNameWarningCheck()
        {
            nameWarningTimer.Stop();
            nameWarningVersion++;
            NameWarning.Text = "";
            NameWarning.Visibility = Visibility.Collapsed;
            // Do not interpret the initial placeholder as an explicit Unbranded choice.
            if (!HasSelectedBrand()) return;
            string name = NameBox.Text.Trim();
            if (name.Length == 0 || name.Length > 150) return;
            nameWarningTimer.Start();
        }

        private async void NameWarningTimer_Tick(object? sender, EventArgs e)
        {
            nameWarningTimer.Stop();
            if (dialogClosed || readOnly || saving || !HasSelectedBrand()) return;
            // Do not overlap checks. A newer input is checked on the next tick.
            if (nameWarningCheckRunning)
            {
                nameWarningTimer.Start();
                return;
            }
            string name = NameBox.Text.Trim();
            if (name.Length == 0 || name.Length > 150) return;
            int? brandId = null;
            if (BrandBox.SelectedItem is ProductLookup brand && brand.Id > 0)
                brandId = brand.Id;
            int version = nameWarningVersion;
            nameWarningCheckRunning = true;
            try
            {
                bool exists = await Task.Run(() => service.ProductNameAndBrandExists(
                    currentUser, name, brandId, product.ProductId));
                if (dialogClosed || saving || version != nameWarningVersion) return;
                if (exists)
                {
                    NameWarning.SetResourceReference(TextBlock.ForegroundProperty, "WarningColor");
                    NameWarning.Text = "A product with the same name and brand already exists. Verify before saving.";
                    NameWarning.Visibility = Visibility.Visible;
                }
            }
            catch (Exception)
            {
                if (dialogClosed || saving || version != nameWarningVersion) return;
                NameWarning.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor");
                NameWarning.Text = "Name and brand check unavailable. Verify manually; barcode validation still applies.";
                NameWarning.Visibility = Visibility.Visible;
            }
            finally { nameWarningCheckRunning = false; }
        }

        private void Input_Changed(object sender, RoutedEventArgs e) { if (ready) UpdatePreview(); }
        private void UpdatePreview()
        {
            if (!ready) return;
            ValidationText.Text = "";
            ProfitText.Text = ""; ConversionText.Text = "";
            try
            {
                if (service.CanViewCosts(currentUser) && ReadNumber(ReferenceCostBox, out decimal cost) && ReadNumber(SellingBox, out decimal price) && cost >= 0 && price > 0)
                {
                    decimal profit = ProductPricingService.CalculateEstimatedProfit(cost, price);
                    decimal margin = ProductPricingService.CalculateMarginPercent(cost, price);
                    decimal? markup = ProductPricingService.CalculateMarkupPercent(cost, price);
                    ProfitText.Text = "Estimated unit profit: Rs. " + profit.ToString("N2") + "  |  Margin: " + margin.ToString("N2") + "%  |  Markup: " + (markup.HasValue ? markup.Value.ToString("N2") + "%" : "N/A");
                    if (price < cost) ProfitText.Text += "  •  Below reference cost";
                    ProfitText.SetResourceReference(TextBlock.ForegroundProperty, price < cost ? "WarningColor" : "SecondaryTextColor");
                }
                if (ReadNumber(FactorBox, out decimal factor) && ReadNumber(PurchaseCostBox, out decimal packageCost) && factor > 0 && packageCost >= 0 && PurchaseUnitBox.SelectedItem is ProductLookup selected)
                    ConversionText.Text = "1 " + selected.Name + " = " + Number(factor) + " " + (SelectedBase()?.Symbol ?? "base units") + "  |  Cost per base unit: Rs. " + Number(ProductPricingService.CalculateUnitCost(packageCost, factor));
            }
            catch (Exception) { ConversionText.Text = "Check the quantity and cost values."; }
            if (!readOnly)
            {
                Product? draft = ReadDraft(out string error);
                if (draft == null) ValidationText.Text = error;
            }
        }
        private Product? ReadDraft(out string error)
        {
            error = "";
            if (!ReadNumber(ReferenceCostBox, out decimal cost) || !ReadNumber(SellingBox, out decimal price) || !ReadNumber(MinimumBox, out decimal minimum)) { error = "Enter valid cost, selling price and minimum stock values."; return null; }
            Product draft = new Product { ProductId = product.ProductId, ProductName = NameBox.Text.Trim(), Barcode = BarcodeBox.Text.Trim(), Description = DescriptionBox.Text.Trim(), ReferenceUnitCost = cost, SellingPrice = price, MinimumStockLevel = minimum, TracksExpiry = ExpiryBox.IsChecked == true, IsActive = product.IsActive, ProductImage = imageBytes, CreatedAt = product.CreatedAt, UpdatedAt = product.UpdatedAt };
            if (CategoryBox.SelectedItem is ProductLookup category) draft.CategoryId = category.Id;
            if (BrandBox.SelectedItem is ProductLookup brand && brand.Id > 0) draft.BrandId = brand.Id;
            ProductLookup? baseUnit = SelectedBase();
            if (baseUnit != null) draft.BaseUnitId = baseUnit.Id;
            error = ProductValidationService.ValidateProduct(draft, baseUnit != null && baseUnit.AllowsDecimal);
            if (error != "") return null;
            return draft;
        }
        private void RefreshPurchaseRows()
        {
            List<PurchaseRow> rows = new List<PurchaseRow>();
            foreach (ProductPurchaseUnit unit in purchaseUnits)
            {
                ProductLookup? lookup = FindUnit(unit.UnitId);
                rows.Add(new PurchaseRow { Unit = unit, Name = lookup?.Name ?? "Unknown unit", Factor = Number(unit.BaseQuantity), Cost = unit.ReferencePurchaseCost.ToString("N2"), Status = unit.IsActive ? "Active" : "Inactive" });
            }
            PurchaseTable.ItemsSource = rows;
        }
        private ProductPurchaseUnit? SelectedPurchase() { return (PurchaseTable.SelectedItem as PurchaseRow)?.Unit; }
        private void PurchaseSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready) return;
            UpdatePurchaseEditor();
        }
        private void UpdatePurchaseEditor()
        {
            ProductPurchaseUnit? item = SelectedPurchase();
            bool selected = item != null;
            bool isDraft = item != null && item.PurchaseUnitId == 0;
            AddUnitButton.IsEnabled = !readOnly && !selected;
            UpdateUnitButton.IsEnabled = ToggleUnitButton.IsEnabled = UseCostButton.IsEnabled = !readOnly && selected;
            RemoveUnitButton.Visibility = !readOnly && isDraft ? Visibility.Visible : Visibility.Collapsed;
            RemoveUnitButton.IsEnabled = !readOnly && isDraft;
            PurchaseUnitBox.IsEnabled = FactorBox.IsEnabled = !readOnly && (!selected || isDraft);
            UpdateUnitButton.Content = isDraft ? "Update configuration" : "Update cost";
            if (item == null)
            {
                ToggleUnitButton.Content = "Toggle status";
                PurchaseEditNote.Text = "Add a configuration, or select an existing row to edit.";
                return;
            }
            PurchaseUnitBox.SelectedValue = item.UnitId;
            FactorBox.Text = Number(item.BaseQuantity);
            PurchaseCostBox.Text = Number(item.ReferencePurchaseCost);
            ToggleUnitButton.Content = item.IsActive ? "Deactivate" : "Activate";
            PurchaseEditNote.Text = isDraft
                ? "Not saved yet. You can change the unit, quantity and cost, or remove this configuration."
                : "Saved configuration. Update cost or status only; add a new configuration to change the unit or quantity.";
        }
        private void ClearEditor()
        {
            PurchaseTable.SelectedItem = null;
            PurchaseUnitBox.SelectedIndex = -1;
            FactorBox.Text = "1";
            PurchaseCostBox.Text = "0";
            UpdatePurchaseEditor();
        }
        private void ClearUnit_Click(object sender, RoutedEventArgs e) { ClearEditor(); }
        private bool ConfigurationExists(ProductPurchaseUnit draft, ProductPurchaseUnit? ignored)
        {
            foreach (ProductPurchaseUnit existing in purchaseUnits)
            {
                if (existing == ignored) continue;
                if (existing.UnitId == draft.UnitId && existing.BaseQuantity == draft.BaseQuantity)
                    return true;
            }
            return false;
        }
        private void AddUnit_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            if (SelectedPurchase() != null) { ValidationText.Text = "Select New / Clear before adding another configuration."; return; }
            ProductLookup? baseUnit = SelectedBase();
            if (baseUnit == null || !(PurchaseUnitBox.SelectedItem is ProductLookup unit) || !unit.IsActive || !ReadNumber(FactorBox, out decimal factor) || !ReadNumber(PurchaseCostBox, out decimal cost)) { ValidationText.Text = "Select active purchase and base units and enter valid quantity and cost."; return; }
            ProductPurchaseUnit item = new ProductPurchaseUnit { UnitId = unit.Id, BaseQuantity = factor, ReferencePurchaseCost = cost };
            string error = ProductValidationService.ValidatePurchaseUnit(item, baseUnit.AllowsDecimal);
            if (error != "") { ValidationText.Text = error; return; }
            if (ConfigurationExists(item, null)) { ValidationText.Text = "Configuration already exists. Activate it if needed."; return; }
            purchaseUnits.Add(item); RefreshPurchaseRows(); ClearEditor(); UpdatePreview();
        }
        private void UpdateUnit_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            ProductPurchaseUnit? item = SelectedPurchase();
            ProductLookup? baseUnit = SelectedBase();
            if (item == null || baseUnit == null || !ReadNumber(PurchaseCostBox, out decimal cost)) { ValidationText.Text = "Select a configuration and enter a valid cost."; return; }
            int unitId = item.UnitId;
            decimal factor = item.BaseQuantity;
            if (item.PurchaseUnitId == 0)
            {
                if (!(PurchaseUnitBox.SelectedItem is ProductLookup unit) || !unit.IsActive || !ReadNumber(FactorBox, out factor))
                { ValidationText.Text = "Select an active purchase unit and enter a valid quantity."; return; }
                unitId = unit.Id;
            }
            ProductPurchaseUnit draft = new ProductPurchaseUnit { UnitId = unitId, BaseQuantity = factor, ReferencePurchaseCost = cost, IsActive = item.IsActive };
            string error = ProductValidationService.ValidatePurchaseUnit(draft, baseUnit.AllowsDecimal);
            if (error != "") { ValidationText.Text = error; return; }
            if (ConfigurationExists(draft, item)) { ValidationText.Text = "Configuration already exists. Activate it if needed."; return; }
            if (item.PurchaseUnitId == 0)
            {
                item.UnitId = draft.UnitId;
                item.BaseQuantity = draft.BaseQuantity;
            }
            item.ReferencePurchaseCost = draft.ReferencePurchaseCost;
            RefreshPurchaseRows();
            SelectPurchaseRow(item);
            UpdatePreview();
        }
        private void SelectPurchaseRow(ProductPurchaseUnit item)
        {
            foreach (PurchaseRow row in PurchaseTable.Items)
            {
                if (row.Unit == item) { PurchaseTable.SelectedItem = row; return; }
            }
        }
        private bool HasPendingPurchaseEdit(ProductPurchaseUnit item)
        {
            if (!ReadNumber(PurchaseCostBox, out decimal cost) || cost != item.ReferencePurchaseCost)
                return true;
            if (item.PurchaseUnitId == 0)
            {
                if (!(PurchaseUnitBox.SelectedItem is ProductLookup unit) || unit.Id != item.UnitId)
                    return true;
                if (!ReadNumber(FactorBox, out decimal factor) || factor != item.BaseQuantity)
                    return true;
            }
            return false;
        }
        private void RemoveUnit_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            ProductPurchaseUnit? item = SelectedPurchase();
            if (item == null || item.PurchaseUnitId != 0) return;
            purchaseUnits.Remove(item);
            RefreshPurchaseRows(); ClearEditor(); UpdatePreview();
        }
        private void ToggleUnit_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            ProductPurchaseUnit? item = SelectedPurchase(); if (item == null) return;
            if (HasPendingPurchaseEdit(item)) { ValidationText.Text = "Update the configuration or clear the pending edit first."; return; }
            if (!item.IsActive && FindUnit(item.UnitId)?.IsActive != true) { ValidationText.Text = "The master unit is inactive."; return; }
            item.IsActive = !item.IsActive; RefreshPurchaseRows(); SelectPurchaseRow(item); UpdatePreview();
        }
        private void UseCost_Click(object sender, RoutedEventArgs e)
        {
            if (readOnly || saving) return;
            ProductPurchaseUnit? item = SelectedPurchase(); if (item == null) return;
            if (HasPendingPurchaseEdit(item)) { ValidationText.Text = "Update the configuration before using its cost, or clear the pending edit."; return; }
            try { ReferenceCostBox.Text = Number(ProductPricingService.CalculateUnitCost(item.ReferencePurchaseCost, item.BaseQuantity)); }
            catch (Exception) { ValidationText.Text = "Unable to calculate reference cost. Check the purchase configuration."; }
        }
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
                bool positiveCost = ReadNumber(ReferenceCostBox, out decimal cost) && cost > 0;
                MarkupBox.IsEnabled = positiveCost && !readOnly;
                if (positiveCost && ReadNumber(SellingBox, out decimal price) && price > 0)
                    MarkupBox.Text = Number(ProductPricingService.CalculateMarkupPercent(cost, price) ?? 0m);
            }
            catch (Exception) { MarkupBox.Text = ""; }
            finally { syncingPrices = false; }
        }
        private void Markup_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || syncingPrices || readOnly) return;
            invalidMarkup = true;
            MarkupError.Text = "Enter valid non-negative markup and a positive cost, or enter selling price directly.";
            if (!ReadNumber(ReferenceCostBox, out decimal cost) || !ReadNumber(MarkupBox, out decimal markup)) return;
            try
            {
                decimal price = ProductPricingService.CalculateSellingPrice(cost, markup);
                syncingPrices = true;
                SellingBox.Text = Number(price);
                invalidMarkup = false; MarkupError.Text = "";
            }
            catch (Exception) { return; }
            finally { syncingPrices = false; }
            UpdatePreview();
        }
        private void ShowImage()
        {
            PreviewImage.Source = null;
            NoImage.Visibility = Visibility.Visible;
            NoImage.Text = "No image";
            if (imageBytes == null) return;
            try
            {
                using MemoryStream stream = new MemoryStream(imageBytes);
                BitmapImage image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = 300; image.StreamSource = stream; image.EndInit(); image.Freeze();
                PreviewImage.Source = image; NoImage.Visibility = Visibility.Collapsed;
            }
            catch (Exception) { NoImage.Text = "Image unavailable"; }
        }
        private void ChooseImage_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog picker = new OpenFileDialog { Filter = "JPEG or PNG image|*.jpg;*.jpeg;*.png", Multiselect = false };
            if (picker.ShowDialog(this) != true) return;
            try
            {
                FileInfo file = new FileInfo(picker.FileName);
                if (file.Length <= 0 || file.Length > 10 * 1024 * 1024) throw new InvalidOperationException("Select an image under 10 MB.");
                using FileStream stream = file.OpenRead();
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                if (!(decoder is JpegBitmapDecoder) && !(decoder is PngBitmapDecoder)) throw new InvalidOperationException("Only genuine JPEG and PNG images are supported.");
                BitmapFrame frame = decoder.Frames[0];
                if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 || (long)frame.PixelWidth * frame.PixelHeight > 24000000) throw new InvalidOperationException("Image dimensions are too large.");
                double scale = Math.Min(1.0, 800.0 / Math.Max(frame.PixelWidth, frame.PixelHeight));
                BitmapSource resized = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                JpegBitmapEncoder encoder = new JpegBitmapEncoder { QualityLevel = 85 }; encoder.Frames.Add(BitmapFrame.Create(resized));
                using MemoryStream output = new MemoryStream(); encoder.Save(output);
                if (output.Length > 2 * 1024 * 1024) throw new InvalidOperationException("Processed image exceeds 2 MB.");
                imageBytes = output.ToArray(); ShowImage(); UpdatePreview();
            }
            catch (InvalidOperationException ex) { ValidationText.Text = ex.Message; }
            catch (Exception) { ValidationText.Text = "Unable to read this image. Select a valid JPEG or PNG."; }
        }
        private void RemoveImage_Click(object sender, RoutedEventArgs e) { imageBytes = null; NoImage.Text = "No image"; ShowImage(); UpdatePreview(); }
        private async Task<bool> ConfirmUnselectedBrandAsync(Product draft)
        {
            // ReadDraft maps the UI-only placeholder to a null BrandId (Unbranded).
            string message;
            try
            {
                bool exists = await Task.Run(() => service.ProductNameAndBrandExists(
                    currentUser, draft.ProductName, null, draft.ProductId));
                if (!exists) return true;
                message = "A product with the same name and no brand already exists. " +
                    "No brand was selected, so this product will be saved as Unbranded. Continue?";
            }
            catch (Exception)
            {
                // Name matching is advisory; the normal save still checks permissions and barcode uniqueness.
                message = "Unable to check for matching unbranded products. " +
                    "Verify manually before continuing. This product will be saved as Unbranded. Continue?";
            }
            Wpf.Ui.Controls.MessageBox confirm = new Wpf.Ui.Controls.MessageBox();
            confirm.Owner = this;
            confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            confirm.ShowInTaskbar = false;
            confirm.Title = "Verify unbranded product";
            confirm.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
            confirm.PrimaryButtonText = "Save anyway";
            confirm.CloseButtonText = "Cancel";
            return await confirm.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (saving || readOnly) return;
            if (!barcodeAvailable) { ValidationText.Text = "Wait for a successful barcode check before saving."; return; }
            if (invalidMarkup) { ValidationText.Text = "Correct markup or enter selling price directly."; return; }
            ProductPurchaseUnit? selected = SelectedPurchase();
            if (selected != null && HasPendingPurchaseEdit(selected))
            {
                ValidationText.Text = "Click " + (selected.PurchaseUnitId == 0 ? "Update configuration" : "Update cost") + " before saving the product, or clear the pending edit.";
                return;
            }
            if (selected == null && PurchaseUnitBox.SelectedItem != null)
            {
                ValidationText.Text = "Click Add configuration before saving the product, or clear the pending configuration.";
                return;
            }
            Product? draft = ReadDraft(out string error);
            if (draft == null) { ValidationText.Text = error; return; }
            ProductLookup? baseUnit = SelectedBase(); if (baseUnit == null) return;
            bool active = false;
            foreach (ProductPurchaseUnit item in purchaseUnits)
            {
                error = ProductValidationService.ValidatePurchaseUnit(item, baseUnit.AllowsDecimal);
                if (error != "") { ValidationText.Text = error; return; }
                if (item.IsActive && FindUnit(item.UnitId)?.IsActive == true) active = true;
            }
            if (draft.IsActive && !active) { ValidationText.Text = "Add at least one active purchase configuration (factor 1 for direct purchases)."; return; }
            string reason = PriceReasonBox.Text.Trim();
            if (product.ProductId > 0 && (draft.ReferenceUnitCost != product.ReferenceUnitCost || draft.SellingPrice != product.SellingPrice))
            {
                error = ProductValidationService.ValidatePriceChangeReason(reason);
                if (error != "") { ValidationText.Text = error; return; }
            }
            bool brandNotSelected = !HasSelectedBrand();
            saving = true;
            nameWarningTimer.Stop();
            nameWarningVersion++;
            FormBody.IsEnabled = SaveButton.IsEnabled = CancelButton.IsEnabled = false; SaveProgress.Visibility = Visibility.Visible;
            bool success = false;
            try
            {
                if (brandNotSelected && !await ConfirmUnselectedBrandAsync(draft)) return;
                await Task.Run(() => { if (draft.ProductId == 0) service.AddProduct(currentUser, draft, purchaseUnits); else service.UpdateProduct(currentUser, draft, purchaseUnits, product.ReferenceUnitCost, product.SellingPrice, reason); });
                success = true;
            }
            catch (InvalidOperationException ex) { ValidationText.Text = ex.Message; }
            catch (Exception) { ValidationText.Text = "Unable to save product. Check the database connection and try again."; }
            finally
            {
                saving = false;
                FormBody.IsEnabled = CancelButton.IsEnabled = true;
                SaveProgress.Visibility = Visibility.Collapsed;
                RefreshBarcodeSaveState();
                // Recheck after a failed write, including a concurrent duplicate.
                if (!success && !dialogClosed)
                {
                    StartBarcodeCheck();
                    StartNameWarningCheck();
                }
            }
            if (success) DialogResult = true;
        }
    }
}
