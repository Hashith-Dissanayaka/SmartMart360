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
    public partial class UnitPage : UserControl
    {
        private readonly User currentUser;
        private readonly UnitService service = new UnitService();
        private List<Unit> allUnits = new List<Unit>();
        private bool ready;
        private bool dataLoaded;
        private bool loading;
        private bool started;
        private bool openingDetails;

        public static readonly DependencyProperty CanWriteProperty =
            DependencyProperty.Register(nameof(CanWrite), typeof(bool),
                typeof(UnitPage), new PropertyMetadata(false));

        public bool CanWrite
        {
            get { return (bool)GetValue(CanWriteProperty); }
            private set { SetValue(CanWriteProperty, value); }
        }

        public UnitPage(User currentUser)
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
                await LoadUnits();
            }
        }

        private async Task LoadUnits(string successMessage = "")
        {
            if (loading || openingDetails) return;
            loading = true;
            dataLoaded = false;
            CanWrite = false;
            btnAddUnit.IsEnabled = false;
            btnRefresh.IsEnabled = false;
            dgUnits.ItemsSource = null;
            txtTotalUnits.Text = "—";
            txtActiveUnits.Text = "—";
            txtInactiveUnits.Text = "—";
            EmptyState.Visibility = Visibility.Visible;
            txtEmptyTitle.Text = "Loading units...";
            txtEmptyMessage.Text = "Reading the database.";
            txtUnitListStatus.Text = "Loading...";
            try
            {
                allUnits = await Task.Run(() => service.GetAll(currentUser));
                int activeCount = 0;
                foreach (Unit unit in allUnits)
                {
                    if (unit.IsActive) activeCount++;
                }
                txtTotalUnits.Text = allUnits.Count.ToString();
                txtActiveUnits.Text = activeCount.ToString();
                txtInactiveUnits.Text = (allUnits.Count - activeCount).ToString();
                dataLoaded = true;
                CanWrite = service.CanManage(currentUser);
                btnAddUnit.IsEnabled = CanWrite;
                ApplyFilters();
                if (successMessage != "")
                    txtUnitListStatus.Text = successMessage + "  |  " + txtUnitListStatus.Text;
            }
            catch (Exception)
            {
                allUnits.Clear();
                dataLoaded = false;
                CanWrite = false;
                btnAddUnit.IsEnabled = false;
                dgUnits.ItemsSource = null;
                EmptyState.Visibility = Visibility.Visible;
                txtEmptyTitle.Text = "Unable to load units";
                txtEmptyMessage.Text = "Check the database connection or sign in again.";
                txtUnitListStatus.Text = "Data unavailable. Use Refresh to retry.";
                if (successMessage != "")
                    txtUnitListStatus.Text = successMessage + " Refresh failed. Please retry.";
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

            List<Unit> filtered = new List<Unit>();
            foreach (Unit unit in allUnits)
            {
                if (!unit.UnitName.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !unit.UnitSymbol.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                if (status == "Active" && !unit.IsActive) continue;
                if (status == "Inactive" && unit.IsActive) continue;
                filtered.Add(unit);
            }
            dgUnits.ItemsSource = filtered;
            dgUnits.SelectedItem = null;
            txtUnitListStatus.Text = "Showing " + filtered.Count + " of " + allUnits.Count + " units";
            if (filtered.Count == 0)
            {
                txtEmptyTitle.Text = "No matching units";
                txtEmptyMessage.Text = "Try another search or filter.";
                if (allUnits.Count == 0)
                {
                    txtEmptyTitle.Text = "No units yet";
                    txtEmptyMessage.Text = "Units will appear here when added.";
                }
                EmptyState.Visibility = Visibility.Visible;
            }
            else EmptyState.Visibility = Visibility.Collapsed;
        }

        private async void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadUnits();
        }

        private async void btnAddUnit_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            UnitDialog dialog = new UnitDialog(currentUser, null, UnitDialogMode.Add);
            if (ShowModal(dialog)) await LoadUnits("Unit created successfully.");
        }

        private async void btnEdit_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            if (((Button)sender).DataContext is Unit unit)
            {
                UnitDialog dialog = new UnitDialog(currentUser, unit, UnitDialogMode.Edit);
                if (ShowModal(dialog)) await LoadUnits("Unit updated successfully.");
            }
        }

        private async void btnStatus_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWrite || loading || openingDetails) return;
            if (((Button)sender).DataContext is Unit unit)
            {
                UnitDialog dialog = new UnitDialog(currentUser, unit, UnitDialogMode.Status);
                if (ShowModal(dialog)) await LoadUnits("Unit status updated successfully.");
            }
        }

        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            cmbStatusFilter.SelectedIndex = 0;
            dgUnits.SelectedItem = null;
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
                    dgUnits.SelectedItem = null;
                return;
            }

            if (e.ClickCount != 2 || FindAncestor<ButtonBase>(source) != null)
                return;

            if (row.Item is Unit unit)
            {
                e.Handled = true;
                await OpenDetails(unit);
            }
        }

        private async void btnDetails_Click(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Unit unit)
                await OpenDetails(unit);
        }

        private async Task OpenDetails(Unit unit)
        {
            if (!dataLoaded || loading || openingDetails) return;
            openingDetails = true;
            btnRefresh.IsEnabled = false;
            btnAddUnit.IsEnabled = false;
            dgUnits.IsEnabled = false;
            txtUnitListStatus.Text = "Loading unit details...";
            try
            {
                Unit fresh = await Task.Run(() => service.GetById(currentUser, unit.UnitId));
                if (IsLoaded)
                {
                    ShowModal(new UnitDialog(currentUser, fresh, UnitDialogMode.Details));
                    ApplyFilters();
                }
            }
            catch (Exception)
            {
                if (IsLoaded)
                    txtUnitListStatus.Text = "Unable to open unit details. Refresh or sign in again.";
            }
            finally
            {
                openingDetails = false;
                dgUnits.IsEnabled = true;
                btnRefresh.IsEnabled = true;
                btnAddUnit.IsEnabled = CanWrite;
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
