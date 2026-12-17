using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Data.Services.Business.MasterData;
using SmartMart360.UI.Views.Dialogs.Business.MasterData;

namespace SmartMart360.UI.Views.Business.MasterData
{
    public partial class CategoryPage : UserControl
    {
        private readonly User currentUser;
        private readonly CategoryService service = new CategoryService();
        private List<Category> allCategories = new List<Category>();
        private bool ready;
        private bool dataLoaded;
        private bool loading;
        private bool started;

        public static readonly DependencyProperty CanWriteProperty =
            DependencyProperty.Register(nameof(CanWrite), typeof(bool),
                typeof(CategoryPage), new PropertyMetadata(false));

        public bool CanWrite
        {
            get { return (bool)GetValue(CanWriteProperty); }
            private set { SetValue(CanWriteProperty, value); }
        }

        public CategoryPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            ready = true;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!started)
            {
                started = true;
                await LoadCategories();
            }
        }

        private async Task LoadCategories(string successMessage = "")
        {
            if (loading) return;
            loading = true;
            dataLoaded = false;
            CanWrite = false;
            btnAddCategory.IsEnabled = false;
            btnRefresh.IsEnabled = false;
            dgCategories.ItemsSource = null;
            txtTotalCategories.Text = "—";
            txtActiveCategories.Text = "—";
            txtInactiveCategories.Text = "—";
            EmptyState.Visibility = Visibility.Visible;
            txtEmptyTitle.Text = "Loading categories...";
            txtEmptyMessage.Text = "Reading the database.";
            txtCategoryListStatus.Text = "Loading...";
            try
            {
                allCategories = await Task.Run(() => service.GetAll(currentUser));
                int activeCount = 0;
                foreach (Category category in allCategories)
                {
                    if (category.IsActive) activeCount++;
                }
                txtTotalCategories.Text = allCategories.Count.ToString();
                txtActiveCategories.Text = activeCount.ToString();
                txtInactiveCategories.Text = (allCategories.Count - activeCount).ToString();
                dataLoaded = true;
                CanWrite = service.CanManage(currentUser);
                btnAddCategory.IsEnabled = CanWrite;
                ApplyFilters();
                if (successMessage != "")
                    txtCategoryListStatus.Text = successMessage + "  |  " + txtCategoryListStatus.Text;
            }
            catch (Exception)
            {
                allCategories.Clear();
                txtEmptyTitle.Text = "Unable to load categories";
                txtEmptyMessage.Text = "Check the database connection or sign in again.";
                txtCategoryListStatus.Text = "Data unavailable. Use Refresh to retry.";
                if (successMessage != "")
                    txtCategoryListStatus.Text = successMessage + " Refresh failed. Please retry.";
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

            List<Category> filtered = new List<Category>();
            foreach (Category category in allCategories)
            {
                if (!category.CategoryName.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                if (status == "Active" && !category.IsActive) continue;
                if (status == "Inactive" && category.IsActive) continue;
                filtered.Add(category);
            }
            dgCategories.ItemsSource = filtered;
            txtCategoryListStatus.Text = "Showing " + filtered.Count + " of " + allCategories.Count + " categories";
            if (filtered.Count == 0)
            {
                txtEmptyTitle.Text = "No matching categories";
                txtEmptyMessage.Text = "Try another search or filter.";
                if (allCategories.Count == 0)
                {
                    txtEmptyTitle.Text = "No categories yet";
                    txtEmptyMessage.Text = "Categories will appear here when added.";
                }
                EmptyState.Visibility = Visibility.Visible;
            }
            else EmptyState.Visibility = Visibility.Collapsed;
        }

        private async void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadCategories();
        }

        private async void btnAddCategory_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite) return;
            CategoryDialog dialog = new CategoryDialog(currentUser, null, CategoryDialogMode.Add);
            if (ShowModal(dialog)) await LoadCategories("Category created successfully.");
        }

        private async void btnEdit_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite) return;
            if (((Button)sender).DataContext is Category category)
            {
                CategoryDialog dialog = new CategoryDialog(currentUser, category, CategoryDialogMode.Edit);
                if (ShowModal(dialog)) await LoadCategories("Category updated successfully.");
            }
        }

        private async void btnStatus_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite) return;
            if (((Button)sender).DataContext is Category category)
            {
                CategoryDialog dialog = new CategoryDialog(currentUser, category, CategoryDialogMode.Status);
                if (ShowModal(dialog)) await LoadCategories("Category status updated successfully.");
            }
        }

        private async void btnDetails_Click(object sender, RoutedEventArgs e)
        {
            if (!dataLoaded || loading) return;
            if (((Button)sender).DataContext is Category category)
            {
                try
                {
                    Category fresh = service.GetById(currentUser, category.CategoryId);
                    ShowModal(new CategoryDialog(currentUser, fresh, CategoryDialogMode.Details));
                }
                catch (Exception)
                {
                    await LoadCategories();
                    txtCategoryListStatus.Text = "Unable to open category details. Refresh or sign in again.";
                }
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
