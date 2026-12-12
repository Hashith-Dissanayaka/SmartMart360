using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Purchasing
{
    public partial class SupplierManagementPage : UserControl
    {
        private readonly User currentUser;
        private readonly SupplierService service = new SupplierService();
        private List<Supplier> suppliers = new List<Supplier>();
        private bool ready, busy, loaded;

        public bool CanManageActions { get { return service.CanManageSuppliers(currentUser); } }

        public SupplierManagementPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            ready = true;
            UpdateButtons();
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!loaded && !busy) await LoadSuppliers();
        }

        private void UpdateButtons()
        {
            if (!ready) return;
            AddButton.Visibility = CanManageActions ? Visibility.Visible : Visibility.Collapsed;
            AddButton.IsEnabled = loaded && !busy && CanManageActions;
            SupplierTable.IsEnabled = loaded && !busy;
            SearchBox.IsEnabled = StatusFilter.IsEnabled = loaded && !busy;
        }

        private async Task LoadSuppliers()
        {
            if (busy) return;
            busy = true;
            Loading.Visibility = Visibility.Visible;
            UpdateButtons();
            try
            {
                suppliers = await Task.Run(() => service.GetSuppliers(currentUser));
                int active = 0;
                foreach (Supplier supplier in suppliers)
                    if (supplier.IsActive) active++;
                TotalText.Text = suppliers.Count.ToString();
                ActiveText.Text = active.ToString();
                InactiveText.Text = (suppliers.Count - active).ToString();
                loaded = true;
                ApplyFilters();
            }
            catch (Exception)
            {
                loaded = false;
                suppliers.Clear();
                SupplierTable.ItemsSource = null;
                TotalText.Text = ActiveText.Text = InactiveText.Text = "—";
                EmptyText.Text = "Unable to load suppliers. Check the connection or sign in again.";
                EmptyText.Visibility = Visibility.Visible;
                ResultText.Text = "Data unavailable. Refresh to retry.";
            }
            finally
            {
                busy = false;
                Loading.Visibility = Visibility.Collapsed;
                UpdateButtons();
            }
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (ready && loaded && !busy) ApplyFilters();
        }

        private void ApplyFilters()
        {
            string search = SearchBox.Text.Trim();
            List<Supplier> filtered = new List<Supplier>();
            foreach (Supplier supplier in suppliers)
            {
                string searchable = supplier.SupplierName + " " + supplier.ContactPerson + " " + supplier.Phone + " " + supplier.Email;
                if (!searchable.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                if (StatusFilter.SelectedIndex == 1 && !supplier.IsActive) continue;
                if (StatusFilter.SelectedIndex == 2 && supplier.IsActive) continue;
                filtered.Add(supplier);
            }
            SupplierTable.ItemsSource = filtered;
            SupplierTable.SelectedIndex = -1;
            ResultText.Text = "Showing " + filtered.Count + " of " + suppliers.Count + " suppliers";
            EmptyText.Text = "No matching suppliers. Change filters or add a supplier.";
            EmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e) { await LoadSuppliers(); }
        private async void Add_Click(object sender, RoutedEventArgs e) { await OpenSupplier(0, false); }

        private Supplier? ActionSupplier(object sender)
        {
            if (sender is FrameworkElement element) return element.DataContext as Supplier;
            return null;
        }

        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            Supplier? supplier = ActionSupplier(sender);
            if (supplier != null) await OpenSupplier(supplier.SupplierId, false);
        }

        private async void Details_Click(object sender, RoutedEventArgs e)
        {
            Supplier? supplier = ActionSupplier(sender);
            if (supplier != null) await OpenSupplier(supplier.SupplierId, true);
        }

        private async void PageRoot_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || busy || !loaded) return;
            DependencyObject? node = e.OriginalSource as DependencyObject;
            Supplier? clicked = null;
            bool actionButton = false;
            bool header = false;
            while (node != null && node != PageRoot)
            {
                if (node is ScrollBar) return;
                if (node is DataGridColumnHeader) header = true;
                if (node is ButtonBase) actionButton = true;
                if (node is DataGridRow row && ItemsControl.ItemsControlFromItemContainer(row) == SupplierTable && row.Item is Supplier item)
                {
                    clicked = item;
                    break;
                }
                if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
                    node = VisualTreeHelper.GetParent(node);
                else if (node is FrameworkContentElement content)
                    node = content.Parent ?? ContentOperations.GetParent(content);
                else if (node is ContentElement contentElement)
                    node = ContentOperations.GetParent(contentElement);
                else node = LogicalTreeHelper.GetParent(node);
            }
            if (clicked == null)
            {
                if (header) return;
                SupplierTable.SelectedIndex = -1;
                if (SupplierTable.IsKeyboardFocusWithin) PageRoot.Focus();
                return;
            }
            if (actionButton || e.ClickCount != 2) return;
            e.Handled = true;
            await OpenSupplier(clicked.SupplierId, true);
        }

        private async Task OpenSupplier(int id, bool readOnly)
        {
            if (busy || !loaded || (!readOnly && !CanManageActions)) return;
            busy = true;
            Loading.Visibility = Visibility.Visible;
            UpdateButtons();
            bool changed = false;
            try
            {
                Supplier supplier;
                if (id == 0) supplier = new Supplier();
                else supplier = await Task.Run(() => service.GetSupplier(currentUser, id));
                Loading.Visibility = Visibility.Collapsed;
                if (!IsLoaded) return;
                changed = ShowModal(new SupplierDialog(currentUser, supplier, readOnly));
            }
            catch (InvalidOperationException ex) { await ShowMessage("Unable to open supplier", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to open supplier", "Check the database connection and try again."); }
            finally { busy = false; Loading.Visibility = Visibility.Collapsed; UpdateButtons(); }
            if (changed && IsLoaded) await LoadSuppliers();
        }

        private async void Status_Click(object sender, RoutedEventArgs e)
        {
            Supplier? row = ActionSupplier(sender);
            if (busy || !loaded || row == null || !CanManageActions) return;
            busy = true;
            UpdateButtons();
            bool changed = false;
            try
            {
                Window? owner = Window.GetWindow(this);
                if (owner == null) return;
                Supplier supplier = await Task.Run(() => service.GetSupplier(currentUser, row.SupplierId));
                if (!IsLoaded) return;
                if (supplier.IsActive != row.IsActive)
                {
                    await ShowMessage("Status changed", "This supplier's status has changed. Refresh and try again.");
                    changed = true;
                }
                else
                {
                    bool active = !supplier.IsActive;
                    Wpf.Ui.Controls.MessageBox confirm = new Wpf.Ui.Controls.MessageBox();
                    confirm.Owner = owner;
                    confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    confirm.ShowInTaskbar = false;
                    confirm.Title = active ? "Activate supplier?" : "Deactivate supplier?";
                    confirm.Content = new TextBlock { Text = supplier.SupplierName + (active ? " — allow new purchases from this supplier." : " — prevent new purchases from this supplier. Existing records will be preserved."), TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
                    confirm.PrimaryButtonText = active ? "Activate" : "Deactivate";
                    confirm.CloseButtonText = "Cancel";
                    if (!active) confirm.PrimaryButtonAppearance = Wpf.Ui.Controls.ControlAppearance.Danger;
                    if (await confirm.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary) return;
                    await Task.Run(() => service.SetStatus(currentUser, supplier.SupplierId, active));
                    changed = true;
                }
            }
            catch (InvalidOperationException ex) { await ShowMessage("Action not allowed", ex.Message); }
            catch (Exception) { await ShowMessage("Unable to update status", "Check the database connection and try again."); }
            finally { busy = false; UpdateButtons(); }
            if (changed && IsLoaded) await LoadSuppliers();
        }

        private bool ShowModal(Window dialog)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null) return false;
            dialog.Owner = owner;
            Grid? root = owner.Content as Grid;
            Border overlay = new Border { Background = new SolidColorBrush(Color.FromArgb(115, 0, 0, 0)) };
            if (root != null)
            {
                Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
                Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count));
                Panel.SetZIndex(overlay, int.MaxValue);
                root.Children.Add(overlay);
            }
            try { return dialog.ShowDialog() == true; }
            finally { if (root != null) root.Children.Remove(overlay); }
        }

        private async Task ShowMessage(string title, string message)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null) return;
            Wpf.Ui.Controls.MessageBox dialog = new Wpf.Ui.Controls.MessageBox();
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.ShowInTaskbar = false;
            dialog.Title = title;
            dialog.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
            dialog.CloseButtonText = "OK";
            await dialog.ShowDialogAsync();
        }
    }
}
