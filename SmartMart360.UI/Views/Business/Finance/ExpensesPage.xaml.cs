using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Finance;
using SmartMart360.Core.Services.Business.Finance;
using SmartMart360.Data.Services.Business.Finance;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Finance
{
    public partial class ExpensesPage : UserControl
    {
        private readonly User currentUser;
        private readonly ExpenseService service = new ExpenseService();
        private List<Expense> allExpenses = new List<Expense>();
        private bool ready;
        private bool loading;
        private bool dataLoaded;
        private bool openingDialog;

        public ExpensesPage(User currentUser)
        {
            this.currentUser = currentUser;
            InitializeComponent();
            cmbCategory.Items.Add("All categories");
            foreach (string category in ExpenseRules.Categories()) cmbCategory.Items.Add(category);
            cmbMethod.Items.Add("All methods");
            foreach (string method in ExpenseRules.PaymentMethods()) cmbMethod.Items.Add(method);
            cmbStatus.Items.Add("All statuses");
            cmbStatus.Items.Add("Active");
            cmbStatus.Items.Add("Voided");
            cmbCategory.SelectedIndex = 0;
            cmbMethod.SelectedIndex = 0;
            cmbStatus.SelectedIndex = 0;
            ready = true;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadExpenses();
        }

        private async Task LoadExpenses(string success = "")
        {
            if (loading || openingDialog) return;
            loading = true;
            dataLoaded = false;
            btnRefresh.IsEnabled = false;
            btnAdd.IsEnabled = false;
            dgExpenses.ItemsSource = null;
            txtToday.Text = txtMonth.Text = txtCount.Text = txtFiltered.Text = "—";
            EmptyState.Visibility = Visibility.Visible;
            txtEmpty.Text = "Loading expenses...";
            txtListStatus.Text = "Reading the database.";
            try
            {
                allExpenses = await Task.Run(() => service.GetAll(currentUser));
                dataLoaded = true;
                ApplyFilters();
                if (success != "") txtListStatus.Text = success + " | " + txtListStatus.Text;
            }
            catch (InvalidOperationException ex)
            {
                SetLoadError(ex.Message, success);
            }
            catch (Exception)
            {
                SetLoadError("Unable to load expenses. Check the database connection and migration.", success);
            }
            finally
            {
                loading = false;
                btnRefresh.IsEnabled = true;
                btnAdd.IsEnabled = dataLoaded;
            }
        }

        private void SetLoadError(string message, string success)
        {
            allExpenses.Clear();
            dataLoaded = false;
            dgExpenses.ItemsSource = null;
            txtToday.Text = txtMonth.Text = txtCount.Text = txtFiltered.Text = "—";
            EmptyState.Visibility = Visibility.Visible;
            txtEmpty.Text = message;
            txtListStatus.Text = (success == "" ? "" : success + " ") + "Use Refresh to retry.";
        }

        private void FiltersChanged(object sender, RoutedEventArgs e)
        {
            if (ready && dataLoaded) ApplyFilters();
        }

        private bool TryDate(string text, out DateTime? result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (!DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime parsed)) return false;
            result = parsed.Date;
            return true;
        }

        private string Money(decimal amount)
        {
            return amount.ToString("N2", CultureInfo.InvariantCulture);
        }

        private void ApplyFilters()
        {
            DateTime today = DateTime.Today;
            decimal dayTotal = 0m;
            decimal monthTotal = 0m;
            foreach (Expense item in allExpenses)
            {
                if (!item.IsActive) continue;
                if (item.ExpenseDate.Date == today) dayTotal += item.Amount;
                if (item.ExpenseDate.Year == today.Year && item.ExpenseDate.Month == today.Month)
                    monthTotal += item.Amount;
            }
            txtToday.Text = Money(dayTotal);
            txtMonth.Text = Money(monthTotal);
            txtFilterError.Visibility = Visibility.Collapsed;
            if (!TryDate(txtFrom.Text, out DateTime? from) || !TryDate(txtTo.Text, out DateTime? to) ||
                (from.HasValue && to.HasValue && from.Value > to.Value))
            {
                txtFilterError.Text = "Use YYYY-MM-DD dates. From date must not be after To date.";
                txtFilterError.Visibility = Visibility.Visible;
                dgExpenses.ItemsSource = null;
                txtCount.Text = txtFiltered.Text = "—";
                EmptyState.Visibility = Visibility.Visible;
                txtEmpty.Text = "Correct the date filters to view results.";
                txtListStatus.Text = "Invalid date range.";
                return;
            }
            string search = txtSearch.Text.Trim();
            string? category = cmbCategory.SelectedItem as string;
            string? method = cmbMethod.SelectedItem as string;
            string? status = cmbStatus.SelectedItem as string;
            List<Expense> filtered = new List<Expense>();
            decimal filteredTotal = 0m;
            foreach (Expense item in allExpenses)
            {
                if (cmbCategory.SelectedIndex > 0 && item.Category != category) continue;
                if (cmbMethod.SelectedIndex > 0 && item.PaymentMethod != method) continue;
                if (cmbStatus.SelectedIndex > 0 && item.Status != status) continue;
                if (from.HasValue && item.ExpenseDate.Date < from.Value) continue;
                if (to.HasValue && item.ExpenseDate.Date > to.Value) continue;
                if (!item.ExpenseNumber.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !item.Description.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !item.Category.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !item.PaymentMethod.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                    !(item.PaymentReference ?? "").Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                filtered.Add(item);
                if (item.IsActive) filteredTotal += item.Amount;
            }
            dgExpenses.ItemsSource = filtered;
            dgExpenses.SelectedItem = null;
            txtCount.Text = filtered.Count.ToString();
            txtFiltered.Text = Money(filteredTotal);
            txtListStatus.Text = "Showing " + filtered.Count + " of " + allExpenses.Count + " records";
            EmptyState.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            txtEmpty.Text = allExpenses.Count == 0 ? "No expenses recorded yet." : "No matching expenses. Try Clear.";
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            txtSearch.Clear();
            txtFrom.Clear();
            txtTo.Clear();
            cmbCategory.SelectedIndex = 0;
            cmbMethod.SelectedIndex = 0;
            cmbStatus.SelectedIndex = 0;
            dgExpenses.SelectedItem = null;
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadExpenses();
        }

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            await OpenDialog(null, ExpenseDialogMode.Add);
        }

        private async void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Expense item && item.IsActive)
                await OpenDialog(item, ExpenseDialogMode.Edit);
        }

        private async void Void_Click(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Expense item && item.IsActive)
                await OpenDialog(item, ExpenseDialogMode.Void);
        }

        private async void Details_Click(object sender, RoutedEventArgs e)
        {
            if (((Button)sender).DataContext is Expense item)
                await OpenDialog(item, ExpenseDialogMode.Details);
        }

        private async Task OpenDialog(Expense? item, ExpenseDialogMode mode)
        {
            if (!dataLoaded || loading || openingDialog) return;
            openingDialog = true;
            dgExpenses.IsEnabled = false;
            btnAdd.IsEnabled = false;
            btnRefresh.IsEnabled = false;
            bool saved = false;
            try
            {
                // Details read current data; edit/void keep the selected revision for stale checks.
                if (mode == ExpenseDialogMode.Details && item != null)
                {
                    int id = item.ExpenseId;
                    item = await Task.Run(() => service.GetById(currentUser, id));
                }
                if (IsLoaded) saved = ShowModal(new ExpenseDialog(currentUser, item, mode));
            }
            catch (InvalidOperationException ex) { txtListStatus.Text = ex.Message; }
            catch (Exception) { txtListStatus.Text = "Unable to open expense. Refresh and try again."; }
            finally
            {
                openingDialog = false;
                dgExpenses.IsEnabled = true;
                btnAdd.IsEnabled = dataLoaded;
                btnRefresh.IsEnabled = true;
            }
            if (saved) await LoadExpenses("Expense saved successfully.");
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
    }
}
