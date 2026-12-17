using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Inventory;
using SmartMart360.Core.Services.Business.Inventory;
using SmartMart360.Data.Services.Business.Inventory;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class SmartRackDialog : Window
    {
        private readonly User currentUser;
        private readonly SmartRackService service;
        private readonly SmartRack? rack;
        private bool saving, initialized;
        private readonly List<RackProduct> allProducts;
        private int? lastProductId;
        public string SavedCode { get; private set; } = "";

        public SmartRackDialog(User user, SmartRackService rackService, IEnumerable<RackProduct> products, SmartRack? existing)
        {
            currentUser = user;
            service = rackService;
            rack = existing;
            allProducts = products.Where(p => p.Active || p.ProductId == rack?.ProductId).OrderBy(p => p.Name).ToList();
            InitializeComponent();
            MaxHeight = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 40);
            ProductBox.ItemsSource = allProducts;
            if (rack != null)
            {
                Title = "Edit rack";
                Heading.Text = "Edit rack configuration";
                Subtitle.Text = rack.Quantity == 0 ? "Empty rack: you may change its assigned product, location and capacity." : "Return all physical stock before changing the assigned product.";
                SaveButton.Content = "Save changes";
                CodeBox.Text = rack.Code;
                NameBox.Text = rack.Name;
                ProductBox.SelectedItem = ProductBox.Items.Cast<RackProduct>().FirstOrDefault(p => p.ProductId == rack.ProductId);
                ProductBox.IsEditable = rack.Quantity == 0;
                ProductBox.IsEnabled = rack.Quantity == 0;
                CapacityBox.Text = rack.Capacity.ToString("0.###", CultureInfo.InvariantCulture);
                RefillBox.Text = rack.RefillLevel.ToString("0.###", CultureInfo.InvariantCulture);
                ActiveBox.IsChecked = rack.Active;
                StockHint.Text = $"Current physical stock: {rack.Quantity:0.###} {rack.Unit}. Capacity cannot be lower than current stock.";
            }
            else if (ProductBox.Items.Count == 0)
            {
                ShowError("No active products with active units are available. Create or activate a product first.");
            }
            initialized = true;
            lastProductId = (ProductBox.SelectedItem as RackProduct)?.ProductId;
            UpdateProductHint();
            Loaded += (_, _) => CodeBox.Focus();
        }
        private void Product_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!initialized || saving) return;
            var product = ProductBox.SelectedItem as RackProduct;
            if (product != null && product.ProductId != lastProductId)
            {
                // Capacity is a physical configuration, never silently reuse a different product's capacity.
                CapacityBox.Text = "";
                RefillBox.Text = "0";
                lastProductId = product.ProductId;
            }
            UpdateProductHint();
        }
        private void Capacity_Changed(object sender, TextChangedEventArgs e) { if (initialized) UpdateCapacityPreview(); }
        private void SuggestRefill_Click(object sender, RoutedEventArgs e)
        {
            if (ProductBox.SelectedItem is RackProduct p && Parse(CapacityBox.Text, out decimal cap) && SmartRackRules.ValidQuantity(cap, p.AllowsDecimal))
                RefillBox.Text = SmartRackRules.SuggestedRefill(cap, p.AllowsDecimal).ToString("0.###", CultureInfo.InvariantCulture);
        }
        private void UpdateCapacityPreview()
        {
            if (!initialized) return;
            var p = ProductBox.SelectedItem as RackProduct;
            bool valid = p != null && Parse(CapacityBox.Text, out decimal cap) && SmartRackRules.ValidQuantity(cap, p.AllowsDecimal);
            SuggestRefillButton.IsEnabled = valid && !saving;
            if (p == null || !Parse(CapacityBox.Text, out decimal capacity) || !SmartRackRules.ValidQuantity(capacity, p.AllowsDecimal))
            { CapacityPreview.Text = "Enter the actual physical rack capacity to preview replenishment."; return; }
            decimal current = rack != null && rack.ProductId == p.ProductId ? rack.Quantity : 0;
            decimal space = Math.Max(0, capacity - current);
            decimal fill = SmartRackRules.MaxFill(space, p.WarehouseUsable, p.AllowsDecimal);
            CapacityPreview.Text = $"Physical stock: {current:0.###} {p.Unit} · free space: {space:0.###} {p.Unit} · fillable now: {fill:0.###} {p.Unit} · short of full: {space - fill:0.###} {p.Unit}.";
            if (capacity < current) CapacityPreview.Text = "Capacity is below the current physical stock. Return stock first.";
        }
        private void UpdateProductHint()
        {
            if (!initialized) return;
            var product = ProductBox.SelectedItem as RackProduct;
            ProductHint.Text = product == null ? "Choose an active product. Its base unit determines quantity precision." :
                (rack != null && rack.Quantity > 0 ? "Product locked until all physical stock is returned. " : "") +
                $"Base unit: {product.Unit}. " + (product.AllowsDecimal ? "Up to 3 decimal places." : "Whole quantities only.");
            CapacityLabel.Text = product == null ? "Maximum capacity *" : $"Maximum capacity ({product.Unit}) *";
            RefillLabel.Text = product == null ? "Refill threshold *" : $"Refill threshold ({product.Unit}) *";
            StockHint.Text = product == null ? "Select a product and enter capacity." : $"Current physical stock: {(rack != null && rack.ProductId == product.ProductId ? rack.Quantity : 0):0.###} {product.Unit}. Capacity must be at least current stock; refill must be lower than capacity.";
            ProductStock.Text = product == null ? "Select a product to view warehouse stock." : $"Warehouse usable: {product.WarehouseUsable:0.###} {product.Unit} · physical: {product.WarehousePhysical:0.###} {product.Unit} · configured racks: {product.AssignedRacks}. Values as of the latest refresh.";
            ProductWarning.Text = product == null ? "" : !product.Active ? "This product or unit is inactive." : product.WarehouseUsable <= 0 ? "No usable warehouse stock. You can configure the rack, but cannot replenish it yet." : "";
            SaveButton.IsEnabled = !saving && product != null && (product.Active || product.ProductId == rack?.ProductId) && SmartRackRules.CanConfigure(currentUser.Role);
            UpdateCapacityPreview();
        }
        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }
        private static bool Parse(string text, out decimal value) => decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (saving || !SmartRackRules.CanConfigure(currentUser.Role)) return;
            ErrorText.Visibility = Visibility.Collapsed;
            string code = CodeBox.Text.Trim(), name = NameBox.Text.Trim();
            bool active = ActiveBox.IsChecked == true;
            if (code.Length == 0 || name.Length == 0) { ShowError("Enter a rack code and rack name / location."); return; }
            if (ProductBox.SelectedItem is not RackProduct product || !Parse(CapacityBox.Text, out decimal capacity) || !Parse(RefillBox.Text, out decimal refill))
            { ShowError("Select a product and enter valid capacity and refill quantities. Use a decimal point (.) if needed."); return; }
            if (ProductBox.IsEditable && !string.Equals(ProductBox.Text, product.Display, StringComparison.OrdinalIgnoreCase))
            { ShowError("Choose a matching product from the drop-down list before saving."); return; }
            try
            {
                if (rack != null) SmartRackRules.ValidateProductChange(rack.ProductId, product.ProductId, rack.Quantity);
                SmartRackRules.ValidateCapacity(capacity, refill, product.AllowsDecimal, rack?.Quantity ?? 0);
                if (!active && (rack?.Quantity ?? 0) > 0) throw new ArgumentException("Return all stock before deactivating the rack.");
            }
            catch (ArgumentException ex) { ShowError(ex.Message); return; }
            if (rack != null && rack.ProductId != product.ProductId && MessageBox.Show(this, $"Change {rack.Code} from {rack.ProductName} to {product.Name}? Previous transfer records remain associated with their original batches.", "Confirm product change", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            int id = rack?.RackId ?? 0, productId = product.ProductId;
            saving = true; Fields.IsEnabled = false; CancelButton.IsEnabled = false; SaveButton.IsEnabled = false; SaveButton.Content = "Saving…";
            try
            {
                await Task.Run(() => service.SaveRack(currentUser, id, productId, code, name, capacity, refill, active, rack?.ProductId));
            }
            catch (Exception ex)
            {
                saving = false; Fields.IsEnabled = true; CancelButton.IsEnabled = true;
                SaveButton.Content = rack == null ? "Create rack" : "Save changes";
                UpdateProductHint(); ShowError(ex.Message); return;
            }
            SavedCode = code;
            saving = false;
            DialogResult = true;
        }
        private void Dialog_Closing(object sender, CancelEventArgs e) { if (saving) e.Cancel = true; }
    }
}
