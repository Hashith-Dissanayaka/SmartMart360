using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Finance;
using SmartMart360.Core.Services.Business.Finance;
using SmartMart360.Data.Services.Business.Finance;

namespace SmartMart360.UI.Views.Dialogs
{
    public enum ExpenseDialogMode { Add, Edit, Details, Void }

    public partial class ExpenseDialog : Window
    {
        private readonly User currentUser;
        private readonly Expense? original;
        private readonly ExpenseDialogMode mode;
        private readonly ExpenseService service = new ExpenseService();
        private bool ready;
        private bool saving;
        private bool reloadRequired;

        public ExpenseDialog(User currentUser, Expense? expense, ExpenseDialogMode mode)
        {
            this.currentUser = currentUser;
            original = expense;
            this.mode = mode;
            InitializeComponent();
            cmbCategory.ItemsSource = ExpenseRules.Categories();
            cmbMethod.ItemsSource = ExpenseRules.PaymentMethods();
            txtDate.Text = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (mode == ExpenseDialogMode.Add)
            {
                Title = "Add Expense";
                txtSubtitle.Text = "Record an operating expense that has already occurred.";
                btnSave.Content = "Create Expense";
            }
            else
            {
                if (expense == null) throw new InvalidOperationException("Select an expense first.");
                if (mode != ExpenseDialogMode.Details && !expense.IsActive)
                    throw new InvalidOperationException("Voided expenses cannot be changed.");
                cmbCategory.SelectedItem = expense.Category;
                cmbMethod.SelectedItem = expense.PaymentMethod;
                txtAmount.Text = expense.Amount.ToString("0.00", CultureInfo.InvariantCulture);
                txtDate.Text = expense.ExpenseDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                txtDescription.Text = expense.Description;
                txtReference.Text = expense.PaymentReference ?? "";
                if (mode == ExpenseDialogMode.Edit)
                {
                    Title = "Edit Expense";
                    txtSubtitle.Text = expense.ExpenseNumber + " | A reason is required for any edit.";
                    ReasonFields.Visibility = Visibility.Visible;
                    txtReasonLabel.Text = "Edit reason *";
                    btnSave.Content = "Save Changes";
                }
                else
                {
                    EditFields.Visibility = Visibility.Collapsed;
                    DetailsCard.Visibility = Visibility.Visible;
                    txtDetails.Text = DetailsText(expense);
                    if (mode == ExpenseDialogMode.Details)
                    {
                        Title = "Expense Details";
                        txtSubtitle.Text = "Read-only expense and audit information.";
                        btnSave.Visibility = Visibility.Collapsed;
                        btnCancel.Content = "Close";
                    }
                    else
                    {
                        Title = "Void Expense?";
                        txtSubtitle.Text = "This record will remain in history but will be excluded from totals. Voiding cannot be undone here.";
                        ReasonFields.Visibility = Visibility.Visible;
                        txtReasonLabel.Text = "Void reason *";
                        btnSave.Content = "Confirm Void";
                        btnSave.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle");
                        btnSave.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                    }
                }
            }
            txtTitle.Text = Title;
            ready = true;
        }

        private string AuditDate(DateTime? date)
        {
            if (!date.HasValue) return "—";
            return date.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        private string DetailsText(Expense item)
        {
            return "Expense ID: " + item.ExpenseId + "\nExpense number: " + item.ExpenseNumber +
                "\nDate: " + item.ExpenseDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) +
                "\nCategory: " + item.Category + "\nAmount: LKR " + item.Amount.ToString("N2", CultureInfo.InvariantCulture) +
                "\nPayment method: " + item.PaymentMethod + "\nReference: " + (item.PaymentReference ?? "—") +
                "\nStatus: " + item.Status + "\n\nDescription:\n" + item.Description +
                "\n\nCreated by user ID: " + item.CreatedBy + "\nCreated: " + AuditDate(item.CreatedAt) +
                "\nUpdated: " + AuditDate(item.UpdatedAt) + "\nRevision: " + item.Revision +
                "\nLast editor user ID: " + (item.LastEditedBy?.ToString() ?? "—") +
                "\nLast edited: " + AuditDate(item.LastEditedAt) + "\nLast edit reason: " + (item.LastEditReason ?? "—") +
                "\nVoided by user ID: " + (item.VoidedBy?.ToString() ?? "—") +
                "\nVoided at: " + AuditDate(item.VoidedAt) + "\nVoid reason: " + (item.VoidReason ?? "—");
        }

        private string ValidateForm(out decimal amount, out DateTime? date)
        {
            amount = 0m;
            date = null;
            if (mode == ExpenseDialogMode.Void) return ExpenseRules.ValidateReason(txtReason.Text);
            if (mode == ExpenseDialogMode.Details) return "";
            string error = ExpenseRules.ParseAmount(txtAmount.Text, out amount);
            if (error != "") return error;
            if (!DateTime.TryParseExact(txtDate.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime parsed)) return "Enter a valid expense date (YYYY-MM-DD).";
            date = parsed.Date;
            error = ExpenseRules.ValidateExpense(cmbCategory.SelectedItem as string, amount, date,
                txtDescription.Text, cmbMethod.SelectedItem as string, txtReference.Text, DateTime.Today);
            if (error != "") return error;
            if (mode == ExpenseDialogMode.Edit) return ExpenseRules.ValidateReason(txtReason.Text);
            return "";
        }

        private void ShowError(string error)
        {
            txtError.Text = error;
            txtError.Visibility = error == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateValidation()
        {
            if (!ready || saving || reloadRequired || mode == ExpenseDialogMode.Details) return;
            string error = ValidateForm(out _, out _);
            ShowError(error);
            btnSave.IsEnabled = error == "";
        }

        private void FieldsChanged(object sender, RoutedEventArgs e)
        {
            UpdateValidation();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (saving || reloadRequired || mode == ExpenseDialogMode.Details) return;
            string error = ValidateForm(out decimal amount, out DateTime? date);
            if (error != "") { ShowError(error); btnSave.IsEnabled = false; return; }
            string? category = cmbCategory.SelectedItem as string;
            string? method = cmbMethod.SelectedItem as string;
            string description = txtDescription.Text;
            string reference = txtReference.Text;
            string reason = txtReason.Text;
            saving = true;
            btnSave.IsEnabled = false;
            btnCancel.IsCancel = false;
            btnCancel.IsEnabled = false;
            btnClose.IsEnabled = false;
            EditFields.IsEnabled = false;
            ReasonFields.IsEnabled = false;
            ShowError("");
            txtSaving.Visibility = Visibility.Visible;
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    if (mode == ExpenseDialogMode.Add)
                        service.Add(currentUser, category, amount, date, description, method, reference);
                    else if (mode == ExpenseDialogMode.Edit)
                        service.Update(currentUser, original!, category, amount, date, description, method, reference, reason);
                    else if (mode == ExpenseDialogMode.Void)
                        service.Void(currentUser, original!, reason);
                });
                success = true;
            }
            catch (InvalidOperationException ex)
            {
                ShowError(ex.Message);
                if (ex.Message.Contains("Refresh", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("voided", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("Only managers", StringComparison.OrdinalIgnoreCase)) reloadRequired = true;
            }
            catch (Exception)
            {
                // A connection loss at commit can have an uncertain outcome. Do not blindly retry.
                reloadRequired = true;
                ShowError("Save could not be confirmed. Close this dialog and Refresh the expense list before trying again.");
            }
            finally
            {
                saving = false;
                btnCancel.IsEnabled = true;
                btnCancel.IsCancel = true;
                btnClose.IsEnabled = true;
                EditFields.IsEnabled = !reloadRequired;
                ReasonFields.IsEnabled = !reloadRequired;
                txtSaving.Visibility = Visibility.Collapsed;
                btnSave.IsEnabled = !success && !reloadRequired;
            }
            if (success) DialogResult = true;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            if (!saving) DialogResult = false;
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (saving) e.Cancel = true;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Height = Math.Min(Height, Math.Max(300, SystemParameters.WorkArea.Height - 30));
            if (mode == ExpenseDialogMode.Add || mode == ExpenseDialogMode.Edit) cmbCategory.Focus();
            else if (mode == ExpenseDialogMode.Void) txtReason.Focus();
            else btnCancel.Focus();
            UpdateValidation();
        }
    }
}
