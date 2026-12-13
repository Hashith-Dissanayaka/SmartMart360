using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Data.Services.Business.MasterData;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.MasterData
{
    public partial class BrandPage : UserControl
    {
        private readonly User currentUser;
        private readonly BrandService service = new BrandService();
        private List<Brand> allBrands = new List<Brand>();
        private bool ready;
        private bool dataLoaded;
        private bool loading;
        private bool started;
        private bool openingDetails;

        public static readonly DependencyProperty CanWriteProperty =
            DependencyProperty.Register(nameof(CanWrite), typeof(bool),
                typeof(BrandPage), new PropertyMetadata(false));

        public bool CanWrite
        {
            get { return (bool)GetValue(CanWriteProperty); }
            private set { SetValue(CanWriteProperty, value); }
        }

        public BrandPage(User currentUser)
        {
            this.currentUser = currentUser;
            InitializeComponent();
            ready = true;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!started || !dataLoaded)
            {
                started = true;
                await LoadBrands();
            }
        }

        private async Task LoadBrands(string successMessage = "")
        {
            if (loading || openingDetails) return;
            loading = true;
            dataLoaded = false;
            CanWrite = false;
            btnAddBrand.IsEnabled = false;
            btnRefresh.IsEnabled = false;
            dgBrands.ItemsSource = null;
            txtTotalBrands.Text = "—";
            txtActiveBrands.Text = "—";
            txtInactiveBrands.Text = "—";
            EmptyState.Visibility = Visibility.Visible;
            txtEmptyTitle.Text = "Loading brands...";
            txtEmptyMessage.Text = "Reading the database.";
            txtBrandListStatus.Text = "Loading...";
            try
            {
                allBrands = await Task.Run(() => service.GetAll(currentUser));
                int activeCount = 0;
                foreach (Brand brand in allBrands)
                {
                    if (brand.IsActive) activeCount++;
                }
                txtTotalBrands.Text = allBrands.Count.ToString();
                txtActiveBrands.Text = activeCount.ToString();
                txtInactiveBrands.Text = (allBrands.Count - activeCount).ToString();
                dataLoaded = true;
                CanWrite = service.CanManage(currentUser);
                btnAddBrand.IsEnabled = CanWrite;
                ApplyFilters();
                if (successMessage != "")
                    txtBrandListStatus.Text = successMessage + "  |  " + txtBrandListStatus.Text;
            }
            catch (Exception)
            {
                allBrands.Clear();
                dataLoaded = false;
                CanWrite = false;
                btnAddBrand.IsEnabled = false;
                dgBrands.ItemsSource = null;
                EmptyState.Visibility = Visibility.Visible;
                txtEmptyTitle.Text = "Unable to load brands";
                txtEmptyMessage.Text = "Check the database connection or sign in again.";
                txtBrandListStatus.Text = "Data unavailable. Use Refresh to retry.";
                if (successMessage != "")
                    txtBrandListStatus.Text = successMessage + " Refresh failed. Please retry.";
            }
            finally
            {
                loading = false;
                btnRefresh.IsEnabled = true;
            }
        }

        private void FiltersChanged(object sender, RoutedEventArgs e)
        {
            if (ready && dataLoaded) ApplyFilters();
        }

        private void ApplyFilters()
        {
            string search = txtSearch.Text.Trim();
            string status = "All Status";
            if (cmbStatusFilter.SelectedValue is string selectedStatus)
                status = selectedStatus;

            List<Brand> filtered = new List<Brand>();
            foreach (Brand brand in allBrands)
            {
                if (!brand.BrandName.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                if (status == "Active" && !brand.IsActive) continue;
                if (status == "Inactive" && brand.IsActive) continue;
                filtered.Add(brand);
            }
            dgBrands.ItemsSource = filtered;
            dgBrands.SelectedItem = null;
            txtBrandListStatus.Text = "Showing " + filtered.Count + " of " + allBrands.Count + " brands";
            if (filtered.Count == 0)
            {
                txtEmptyTitle.Text = "No matching brands";
                txtEmptyMessage.Text = "Try another search or filter.";
                if (allBrands.Count == 0)
                {
                    txtEmptyTitle.Text = "No brands yet";
                    txtEmptyMessage.Text = "Brands will appear here when added.";
                }
                EmptyState.Visibility = Visibility.Visible;
            }
            else EmptyState.Visibility = Visibility.Collapsed;
        }

        private async void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadBrands();
        }

        private async void btnAddBrand_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            BrandDialog dialog = new BrandDialog(currentUser, null, BrandDialogMode.Add);
            if (ShowModal(dialog)) await LoadBrands("Brand created successfully.");
        }

        private async void btnEdit_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            if (((Button)sender).DataContext is Brand brand)
            {
                BrandDialog dialog = new BrandDialog(currentUser, brand, BrandDialogMode.Edit);
                if (ShowModal(dialog)) await LoadBrands("Brand updated successfully.");
            }
        }

        private async void btnStatus_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            if (((Button)sender).DataContext is Brand brand)
            {
                BrandDialog dialog = new BrandDialog(currentUser, brand, BrandDialogMode.Status);
                if (ShowModal(dialog)) await LoadBrands("Brand status updated successfully.");
            }
        }

        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            cmbStatusFilter.SelectedIndex = 0;
            dgBrands.SelectedItem = null;
        }

        // Only an actual row opens details. Headers, scrollbars, empty space
        // and action buttons must not trigger the row double-click action.
        private static T? FindAncestor<T>(DependencyObject? node)
            where T : DependencyObject
        {
            while (node != null)
            {
                if (node is T match) return match;
                if (node is Visual || node is Visual3D)
                    node = VisualTreeHelper.GetParent(node);
                else if (node is FrameworkContentElement content)
                    node = content.Parent;
                else if (node is ContentElement element)
                    node = ContentOperations.GetParent(element);
                else
                    node = LogicalTreeHelper.GetParent(node);
            }
            return null;
        }

        private async void Grid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject? source = e.OriginalSource as DependencyObject;
            DataGridRow? row = FindAncestor<DataGridRow>(source);
            if (row == null)
            {
                if (FindAncestor<ScrollBar>(source) == null)
                    dgBrands.SelectedItem = null;
                return;
            }

            if (e.ClickCount != 2 || FindAncestor<ButtonBase>(source) != null)
                return;

            if (row.Item is Brand brand)
            {
                e.Handled = true;
                await OpenDetails(brand);
            }
        }

        private async void btnDetails_Click(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Brand brand)
                await OpenDetails(brand);
        }

        private async Task OpenDetails(Brand brand)
        {
            if (!dataLoaded || loading || openingDetails) return;
            openingDetails = true;
            btnRefresh.IsEnabled = false;
            btnAddBrand.IsEnabled = false;
            dgBrands.IsEnabled = false;
            txtBrandListStatus.Text = "Loading brand details...";
            try
            {
                Brand fresh = await Task.Run(() => service.GetById(currentUser, brand.BrandId));
                if (IsLoaded)
                {
                    ShowModal(new BrandDialog(currentUser, fresh, BrandDialogMode.Details));
                    ApplyFilters();
                }
            }
            catch (Exception)
            {
                if (IsLoaded)
                    txtBrandListStatus.Text = "Unable to open brand details. Refresh or sign in again.";
            }
            finally
            {
                openingDetails = false;
                dgBrands.IsEnabled = true;
                btnRefresh.IsEnabled = true;
                btnAddBrand.IsEnabled = CanWrite;
            }
        }

        // Use the existing owner-window dimming pattern.
        private bool ShowModal(Window dialog)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null) return false;
            dialog.Owner = owner;
            Grid? root = owner.Content as Grid;
            Border overlay = new Border();
            overlay.Background = new SolidColorBrush(Color.FromArgb(115, 0, 0, 0));
            if (root != null)
            {
                Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
                Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count));
                Panel.SetZIndex(overlay, int.MaxValue);
                root.Children.Add(overlay);
            }
            try { return dialog.ShowDialog() == true; }
            finally
            {
                if (root != null) root.Children.Remove(overlay);
            }
        }
    }
}
