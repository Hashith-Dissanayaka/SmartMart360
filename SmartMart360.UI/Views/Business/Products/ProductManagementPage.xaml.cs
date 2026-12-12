using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Products;
using SmartMart360.Data.Services.Business.Products;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Products
{
    public partial class ProductManagementPage : UserControl
    {
        private readonly User currentUser;
        private readonly ProductService service = new ProductService();
        private List<ProductListItem> products = new List<ProductListItem>();
        private bool ready, busy, loaded;
        private bool gridView = true;
        private const int GridPageSize = 24;
        private int gridPage, imageRevision;
        private List<ProductListItem> filteredProducts = new List<ProductListItem>();
        private readonly SemaphoreSlim imageGate = new SemaphoreSlim(1, 1);

        public bool CanManageActions { get { return service.CanManageProducts(currentUser); } }

        public ProductManagementPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            ready = true;
            UpdateButtons();
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!loaded && !busy) await LoadProducts();
            else if (loaded && gridView && !busy) ShowGridPage(null);
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            // Discard any image result from a page that is no longer displayed.
            imageRevision++;
        }

        private async Task LoadProducts()
        {
            if (busy) return;
            busy = true;
            imageRevision++;
            Loading.Visibility = Visibility.Visible;
            UpdateButtons();
            try
            {
                products = await Task.Run(() => service.GetProducts(currentUser));
                int active = 0;
                List<string> categories = new List<string>();
                List<string> brands = new List<string>();
                foreach (ProductListItem product in products)
                {
                    if (product.IsActive) active++;
                    if (!categories.Contains(product.CategoryName)) categories.Add(product.CategoryName);
                    if (!brands.Contains(product.BrandName)) brands.Add(product.BrandName);
                }
                categories.Sort(); brands.Sort();
                categories.Insert(0, "All categories"); brands.Insert(0, "All brands");
                string? oldCategory = CategoryFilter.SelectedItem as string;
                string? oldBrand = BrandFilter.SelectedItem as string;
                CategoryFilter.ItemsSource = categories; BrandFilter.ItemsSource = brands;
                CategoryFilter.SelectedIndex = 0; BrandFilter.SelectedIndex = 0;
                if (oldCategory != null && categories.Contains(oldCategory)) CategoryFilter.SelectedItem = oldCategory;
                if (oldBrand != null && brands.Contains(oldBrand)) BrandFilter.SelectedItem = oldBrand;
                TotalText.Text = products.Count.ToString(); ActiveText.Text = active.ToString();
                InactiveText.Text = (products.Count - active).ToString();
                loaded = true;
                ApplyFilters();
            }
            catch (Exception)
            {
                loaded = false; products.Clear(); filteredProducts.Clear(); ProductTable.ItemsSource = null; ProductCards.ItemsSource = null;
                TotalText.Text = ActiveText.Text = InactiveText.Text = "—";
                EmptyText.Text = "Unable to load products. Check the connection or sign in again.";
                EmptyText.Visibility = Visibility.Visible; ResultText.Text = "Data unavailable. Refresh to retry.";
            }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (ready && loaded && !busy) ApplyFilters();
        }

        private void ApplyFilters()
        {
            string search = SearchBox.Text.Trim().ToLowerInvariant();
            string? category = CategoryFilter.SelectedItem as string;
            string? brand = BrandFilter.SelectedItem as string;
            List<ProductListItem> filtered = new List<ProductListItem>();
            foreach (ProductListItem product in products)
            {
                string searchable = product.ProductName + " " + product.Barcode + " " + product.BrandName;
                if (!searchable.ToLowerInvariant().Contains(search)) continue;
                if (CategoryFilter.SelectedIndex > 0 && product.CategoryName != category) continue;
                if (BrandFilter.SelectedIndex > 0 && product.BrandName != brand) continue;
                if (StatusFilter.SelectedIndex == 1 && !product.IsActive) continue;
                if (StatusFilter.SelectedIndex == 2 && product.IsActive) continue;
                filtered.Add(product);
            }
            filteredProducts = filtered;
            ProductTable.ItemsSource = filtered;
            gridPage = 0;
            if (gridView) ShowGridPage(null);
            ResultText.Text = "Showing " + filtered.Count + " of " + products.Count + " products";
            EmptyText.Text = "No matching products. Change filters or add a product.";
            EmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateButtons();
        }

        private ProductListItem? SelectedProduct()
        {
            if (gridView && ProductCards.SelectedItem is ProductCardItem card) return card.Product;
            if (gridView) return null;
            return ProductTable.SelectedItem as ProductListItem;
        }
        private void UpdateButtons()
        {
            if (!ready) return;
            bool manage = CanManageActions;
            AddButton.Visibility = manage ? Visibility.Visible : Visibility.Collapsed;
            AddButton.IsEnabled = loaded && !busy && manage;
            ProductTable.IsEnabled = ProductCards.IsEnabled = loaded && !busy;
            GridPager.Visibility = gridView && loaded && filteredProducts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PreviousGridButton.IsEnabled = loaded && !busy && gridPage > 0;
            NextGridButton.IsEnabled = loaded && !busy && gridPage + 1 < GridPageCount();
        }
        private void Selection_Changed(object sender, SelectionChangedEventArgs e) { UpdateButtons(); }
        private void SetView(bool grid)
        {
            ProductListItem? selected = SelectedProduct(); gridView = grid;
            ProductTable.Visibility = grid ? Visibility.Collapsed : Visibility.Visible;
            ProductCards.Visibility = grid ? Visibility.Visible : Visibility.Collapsed;
            FrameworkElement view = ProductTable;
            if (grid)
            {
                if (selected != null)
                {
                    int index = filteredProducts.IndexOf(selected);
                    if (index >= 0) gridPage = index / GridPageSize;
                }
                ShowGridPage(selected);
                view = ProductCards;
            }
            else
            {
                imageRevision++;
                ProductCards.ItemsSource = null;
                ProductTable.SelectedItem = selected;
            }
            if (SystemParameters.ClientAreaAnimation)
                view.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(180)));
            UpdateButtons();
        }
        private int GridPageCount()
        {
            return Math.Max(1, (filteredProducts.Count + GridPageSize - 1) / GridPageSize);
        }

        private void PreviousGrid_Click(object sender, RoutedEventArgs e)
        {
            if (busy || gridPage == 0) return;
            gridPage--;
            ShowGridPage(null);
        }

        private void NextGrid_Click(object sender, RoutedEventArgs e)
        {
            if (busy || gridPage + 1 >= GridPageCount()) return;
            gridPage++;
            ShowGridPage(null);
        }

        private void ShowGridPage(ProductListItem? selected)
        {
            int revision = ++imageRevision;
            gridPage = Math.Max(0, Math.Min(gridPage, GridPageCount() - 1));
            List<ProductCardItem> cards = new List<ProductCardItem>();
            int start = gridPage * GridPageSize;
            int end = Math.Min(start + GridPageSize, filteredProducts.Count);
            for (int i = start; i < end; i++)
                cards.Add(new ProductCardItem(filteredProducts[i]));
            ProductCards.ItemsSource = cards;
            GridPageText.Text = (gridPage + 1) + " / " + GridPageCount();
            if (selected != null)
            {
                foreach (ProductCardItem card in cards)
                    if (card.Product == selected) ProductCards.SelectedItem = card;
            }
            else if (cards.Count > 0)
                ProductCards.ScrollIntoView(cards[0]);
            UpdateButtons();
            LoadGridImages(cards, revision);
        }

        private async void LoadGridImages(List<ProductCardItem> cards, int revision)
        {
            List<int> ids = new List<int>();
            foreach (ProductCardItem card in cards)
                if (card.Product.HasImage) ids.Add(card.Product.ProductId);
            if (ids.Count == 0) return;
            // Serialize image requests; skip stale requests after quick filtering/navigation.
            await imageGate.WaitAsync();
            try
            {
                if (revision != imageRevision || !gridView || !IsLoaded) return;
                Dictionary<int, BitmapSource> images = await Task.Run(() => ReadThumbnails(ids));
                if (revision != imageRevision || !gridView || !IsLoaded) return;
                foreach (ProductCardItem card in cards)
                {
                    if (!card.Product.HasImage) continue;
                    if (images.TryGetValue(card.Product.ProductId, out BitmapSource? image))
                        card.SetImage(image, "");
                    else card.SetImage(null, "Image unavailable");
                }
            }
            catch (Exception)
            {
                if (revision == imageRevision && gridView && IsLoaded)
                    foreach (ProductCardItem card in cards)
                        if (card.Product.HasImage) card.SetImage(null, "Image unavailable — refresh");
            }
            finally { imageGate.Release(); }
        }

        private Dictionary<int, BitmapSource> ReadThumbnails(List<int> ids)
        {
            Dictionary<int, BitmapSource> result = new Dictionary<int, BitmapSource>();
            Dictionary<int, byte[]> images = service.GetProductImages(currentUser, ids);
            foreach (KeyValuePair<int, byte[]> entry in images)
            {
                try
                {
                    using MemoryStream stream = new MemoryStream(entry.Value);
                    BitmapImage image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth = 240;
                    image.StreamSource = stream;
                    image.EndInit();
                    image.Freeze();
                    result.Add(entry.Key, image);
                }
                catch (Exception) { /* A corrupt image must not hide the product card. */ }
            }
            return result;
        }

        private void List_Click(object sender, RoutedEventArgs e) { SetView(false); }
        private void Grid_Click(object sender, RoutedEventArgs e) { SetView(true); }
        private async void Refresh_Click(object sender, RoutedEventArgs e) { await LoadProducts(); }
        private async void Add_Click(object sender, RoutedEventArgs e) { await OpenProduct(0, false); }
        private ProductListItem? ActionProduct(object sender)
        {
            // Use the clicked row/card, never an unrelated selected row.
            if (sender is FrameworkElement element) return element.DataContext as ProductListItem;
            return null;
        }
        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (ActionProduct(sender) is ProductListItem p) await OpenProduct(p.ProductId, false);
        }
        private async void Details_Click(object sender, RoutedEventArgs e)
        {
            if (ActionProduct(sender) is ProductListItem p) await OpenProduct(p.ProductId, true);
        }
        private async void Price_Click(object sender, RoutedEventArgs e)
        {
            ProductListItem? row = ActionProduct(sender);
            if (row == null || busy || !loaded || !CanManageActions) return;
            busy = true; UpdateButtons(); Loading.Visibility = Visibility.Visible;
            bool changed = false;
            try
            {
                Product product = await Task.Run(() => service.GetProduct(currentUser, row.ProductId));
                List<ProductPriceHistory> history = await Task.Run(() => service.GetPriceHistory(currentUser, row.ProductId));
                Loading.Visibility = Visibility.Collapsed;
                if (!IsLoaded) return;
                changed = ShowModal(new ProductPriceDialog(currentUser, product, row.UnitSymbol, history));
            }
            catch (InvalidOperationException ex) { await ShowMessage("Unable to open prices", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to open prices", "Check the database and price history migration."); }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
            if (changed) { await LoadProducts(); await ShowMessage("Success", "Prices updated and history recorded."); }
        }

        private async void PageRoot_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || busy || !loaded) return;

            DependencyObject? node = e.OriginalSource as DependencyObject;
            ProductListItem? clickedProduct = null;
            bool actionButton = false;

            // Walk up from the actual clicked element, not the selected item.
            while (node != null && node != PageRoot)
            {
                // Scrollbar interaction must not clear the current selection.
                if (node is ScrollBar) return;
                if (node is ButtonBase) actionButton = true;

                if (gridView && node is ListBoxItem cardItem &&
                    ItemsControl.ItemsControlFromItemContainer(cardItem) == ProductCards &&
                    cardItem.DataContext is ProductCardItem card)
                {
                    clickedProduct = card.Product;
                    break;
                }

                if (!gridView && node is DataGridRow row &&
                    ItemsControl.ItemsControlFromItemContainer(row) == ProductTable &&
                    row.Item is ProductListItem product)
                {
                    clickedProduct = product;
                    break;
                }

                if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
                    node = VisualTreeHelper.GetParent(node);
                else if (node is FrameworkContentElement content)
                    node = content.Parent ?? ContentOperations.GetParent(content);
                else if (node is ContentElement contentElement)
                    node = ContentOperations.GetParent(contentElement);
                else
                    node = LogicalTreeHelper.GetParent(node);
            }

            if (clickedProduct == null)
            {
                // A click outside a product clears selection in both views.
                ProductCards.SelectedIndex = -1;
                ProductTable.SelectedIndex = -1;

                // Remove the old keyboard-focus outline as well.
                if (ProductCards.IsKeyboardFocusWithin || ProductTable.IsKeyboardFocusWithin)
                    PageRoot.Focus();
                return;
            }

            // Leave action buttons and normal single-click selection unchanged.
            if (actionButton || e.ClickCount != 2) return;

            // Open only the product actually double-clicked.
            e.Handled = true;
            await OpenProduct(clickedProduct.ProductId, true);
        }

        private async Task OpenProduct(int id, bool readOnly)
        {
            if (busy || !loaded || (!readOnly && !service.CanManageProducts(currentUser))) return;
            busy = true; UpdateButtons(); Loading.Visibility = Visibility.Visible;
            bool changed = false;
            try
            {
                Product product = await Task.Run(() => id == 0 ? new Product() : service.GetProduct(currentUser, id));
                List<ProductLookup> categories = await Task.Run(() => service.GetCategories(currentUser, false));
                List<ProductLookup> brands = await Task.Run(() => service.GetBrands(currentUser, false));
                List<ProductLookup> units = await Task.Run(() => service.GetUnits(currentUser, false));
                List<ProductPurchaseUnit> purchaseUnits = new List<ProductPurchaseUnit>();
                if (id > 0 && service.CanViewCosts(currentUser)) purchaseUnits = await Task.Run(() => service.GetPurchaseUnits(currentUser, id));
                Loading.Visibility = Visibility.Collapsed;
                if (!IsLoaded) return;
                ProductDialog dialog = new ProductDialog(currentUser, product, purchaseUnits, categories, brands, units, readOnly);
                changed = ShowModal(dialog);
            }
            catch (InvalidOperationException ex) { await ShowMessage("Unable to open product", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to open product", "Check the database connection and try again."); }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
            if (changed) { await LoadProducts(); await ShowMessage("Success", "Product saved successfully."); }
        }

        private async void Status_Click(object sender, RoutedEventArgs e)
        {
            ProductListItem? product = ActionProduct(sender);
            if (busy || !loaded || product == null || !service.CanManageProducts(currentUser)) return;
            busy = true; UpdateButtons();
            bool changed = false;
            try
            {
                Window? owner = Window.GetWindow(this);
                if (owner == null) return;
                bool active = !product.IsActive;
                Wpf.Ui.Controls.MessageBox confirm = new Wpf.Ui.Controls.MessageBox();
                confirm.Owner = owner; confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner; confirm.ShowInTaskbar = false;
                confirm.Title = active ? "Activate product?" : "Deactivate product?";
                confirm.Content = new TextBlock { Text = product.ProductName + " — confirm status change. Existing records will be preserved.", TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
                confirm.PrimaryButtonText = active ? "Activate" : "Deactivate"; confirm.CloseButtonText = "Cancel";
                if (!active) confirm.PrimaryButtonAppearance = Wpf.Ui.Controls.ControlAppearance.Danger;
                if (await confirm.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary) return;
                await Task.Run(() => service.SetProductStatus(currentUser, product.ProductId, active));
                changed = true;
            }
            catch (InvalidOperationException ex) { await ShowMessage("Action not allowed", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to update status", "Check the database connection and try again."); }
            finally { busy = false; UpdateButtons(); }
            if (changed) await LoadProducts();
        }
        private bool ShowModal(Window dialog)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null) return false;
            dialog.Owner = owner;
            Grid? root = owner.Content as Grid;
            Border overlay = new Border { Background = new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)) };
            if (root != null) { Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count)); Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count)); Panel.SetZIndex(overlay, int.MaxValue); root.Children.Add(overlay); }
            try { return dialog.ShowDialog() == true; }
            finally { if (root != null) root.Children.Remove(overlay); }
        }
        private async Task ShowMessage(string title, string message)
        {
            Window? owner = Window.GetWindow(this); if (owner == null) return;
            Wpf.Ui.Controls.MessageBox dialog = new Wpf.Ui.Controls.MessageBox();
            dialog.Owner = owner; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner; dialog.ShowInTaskbar = false;
            dialog.Title = title; dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 }; dialog.CloseButtonText = "OK";
            await dialog.ShowDialogAsync();
        }
    }
    // Standard WPF binding notification: only the thumbnail/status changes.
    public class ProductCardItem : INotifyPropertyChanged
    {
        public ProductListItem Product { get; }
        public BitmapSource? Thumbnail { get; private set; }
        public string ImageStatus { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public ProductCardItem(ProductListItem product)
        {
            Product = product;
            ImageStatus = product.HasImage ? "Loading image..." : "No image";
        }

        public void SetImage(BitmapSource? image, string status)
        {
            Thumbnail = image;
            ImageStatus = status;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImageStatus)));
        }
    }
}
