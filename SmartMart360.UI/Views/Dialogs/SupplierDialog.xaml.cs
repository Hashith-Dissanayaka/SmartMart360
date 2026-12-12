using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class SupplierDialog : Window
    {
        private readonly User currentUser;
        private readonly Supplier supplier;
        private readonly SupplierService service = new SupplierService();
        private readonly bool readOnly;
        private bool saving;
        private bool closed;
        private bool nameChecking;
        private bool nameVerified;
        private bool showNameRequired;
        private int nameVersion;
        private readonly DispatcherTimer nameTimer = new DispatcherTimer();

        public SupplierDialog(User user, Supplier item, bool viewOnly)
        {
            currentUser = user;
            supplier = item;
            readOnly = viewOnly || !service.CanManageSuppliers(user);
            InitializeComponent();
            if (readOnly) Heading.Text = "Supplier details";
            else if (item.SupplierId > 0) Heading.Text = "Edit supplier";
            else Heading.Text = "Add supplier";

            if (item.SupplierId > 0)
            {
                Subtitle.Text = "Supplier #" + item.SupplierId + (item.IsActive ? "  •  Active" : "  •  Inactive");
                SaveButton.Content = "Update supplier";
                AuditText.Text = "Created: " + item.CreatedAt.ToString("yyyy-MM-dd HH:mm") +
                    "    Updated: " + item.UpdatedAt.ToString("yyyy-MM-dd HH:mm");
            }
            else
                Subtitle.Text = "Register supplier contact details and credit terms.";

            NameBox.Text = item.SupplierName;
            ContactBox.Text = item.ContactPerson ?? "";
            PhoneBox.Text = item.Phone ?? "";
            EmailBox.Text = item.Email ?? "";
            TaxBox.Text = item.TaxRegistrationNumber ?? "";
            AddressBox.Text = item.Address ?? "";
            CreditBox.Text = item.DefaultCreditDays.ToString();
            NotesBox.Text = item.Notes ?? "";
            if (readOnly)
            {
                NameBox.IsReadOnly = ContactBox.IsReadOnly = PhoneBox.IsReadOnly = EmailBox.IsReadOnly = true;
                TaxBox.IsReadOnly = AddressBox.IsReadOnly = CreditBox.IsReadOnly = NotesBox.IsReadOnly = true;
                SaveButton.Visibility = Visibility.Collapsed;
                CancelButton.Content = "Close";
            }
            else
            {
                nameTimer.Interval = TimeSpan.FromMilliseconds(500);
                nameTimer.Tick += NameTimer_Tick;
                NameBox.TextChanged += NameChanged;
                EmailBox.TextChanged += EmailChanged;
                CreditBox.TextChanged += CreditChanged;
                NameBox.LostFocus += NameLostFocus;
                EmailBox.LostFocus += EmailLostFocus;
                CreditBox.LostFocus += CreditLostFocus;
                SaveButton.IsEnabled = false;
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (!readOnly)
            {
                ShowFieldError(EmailBox, EmailError, SupplierValidationService.ValidateEmail(EmailBox.Text));
                ShowFieldError(CreditBox, CreditError, CreditErrorMessage());
                QueueNameCheck();
            }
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

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (saving)
            {
                e.Cancel = true;
                return;
            }
            closed = true;
            nameTimer.Stop();
            nameTimer.Tick -= NameTimer_Tick;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (!saving) DialogResult = false;
        }

        private void ShowFieldError(System.Windows.Controls.TextBox field, TextBlock message, string error)
        {
            message.Text = error;
            if (error == "")
            {
                message.Visibility = Visibility.Collapsed;
                field.ClearValue(Control.BorderBrushProperty);
                field.ClearValue(Control.BorderThicknessProperty);
            }
            else
            {
                message.Visibility = Visibility.Visible;
                field.SetResourceReference(Control.BorderBrushProperty, "DangerColor");
                field.BorderThickness = new Thickness(1);
            }
        }

        private void ShowNameCheck(string message)
        {
            RetryNameButton.Visibility = Visibility.Collapsed;
            NameCheckText.Text = message;
            NameCheckText.Visibility = message == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        private string CreditErrorMessage()
        {
            if (!int.TryParse(CreditBox.Text.Trim(), out int days))
                return "Enter whole-number credit days between 0 and 365.";
            return SupplierValidationService.ValidateCreditDays(days);
        }

        private void RefreshSaveState()
        {
            SaveButton.IsEnabled = !closed && !readOnly && !saving && nameVerified &&
                SupplierValidationService.ValidateName(NameBox.Text) == "" &&
                SupplierValidationService.ValidateEmail(EmailBox.Text) == "" && CreditErrorMessage() == "";
        }

        private void NameChanged(object sender, TextChangedEventArgs e)
        {
            showNameRequired = true;
            ValidationText.Text = "";
            QueueNameCheck();
        }

        private void EmailChanged(object sender, TextChangedEventArgs e)
        {
            ValidationText.Text = "";
            ShowFieldError(EmailBox, EmailError, SupplierValidationService.ValidateEmail(EmailBox.Text));
            RefreshSaveState();
        }

        private void CreditChanged(object sender, TextChangedEventArgs e)
        {
            ValidationText.Text = "";
            ShowFieldError(CreditBox, CreditError, CreditErrorMessage());
            RefreshSaveState();
        }

        private void NameLostFocus(object sender, RoutedEventArgs e)
        {
            showNameRequired = true;
            string error = SupplierValidationService.ValidateName(NameBox.Text);
            if (error != "") ShowFieldError(NameBox, NameError, error);
        }

        private void EmailLostFocus(object sender, RoutedEventArgs e)
        {
            ShowFieldError(EmailBox, EmailError, SupplierValidationService.ValidateEmail(EmailBox.Text));
        }

        private void CreditLostFocus(object sender, RoutedEventArgs e)
        {
            ShowFieldError(CreditBox, CreditError, CreditErrorMessage());
        }

        private void QueueNameCheck()
        {
            if (closed || readOnly) return;
            nameTimer.Stop();
            nameVersion++;
            nameVerified = false;
            string error = SupplierValidationService.ValidateName(NameBox.Text);
            ShowFieldError(NameBox, NameError, showNameRequired ? error : "");
            ShowNameCheck("");
            if (error == "")
            {
                ShowNameCheck("Waiting to check supplier name...");
                nameTimer.Start();
            }
            RefreshSaveState();
        }

        private async void NameTimer_Tick(object? sender, EventArgs e)
        {
            nameTimer.Stop();
            if (closed || readOnly || saving) return;
            if (nameChecking)
            {
                // Keep at most one database name query in flight.
                nameTimer.Start();
                return;
            }
            string name = NameBox.Text.Trim();
            if (SupplierValidationService.ValidateName(name) != "") return;
            int version = nameVersion;
            nameChecking = true;
            ShowNameCheck("Checking supplier name...");
            try
            {
                bool exists = await Task.Run(() => service.SupplierNameExists(currentUser, name, supplier.SupplierId));
                if (closed || version != nameVersion) return;
                nameVerified = !exists;
                ShowNameCheck("");
                if (exists)
                    ShowFieldError(NameBox, NameError, "A supplier with this name already exists. Check inactive suppliers too.");
                else
                    ShowFieldError(NameBox, NameError, "");
            }
            catch (Exception)
            {
                if (closed || version != nameVersion) return;
                nameVerified = false;
                ShowNameCheck("Unable to check supplier name. Check the connection and retry.");
                RetryNameButton.Visibility = Visibility.Visible;
            }
            finally
            {
                nameChecking = false;
                if (!closed) RefreshSaveState();
            }
        }

        private void RetryName_Click(object sender, RoutedEventArgs e)
        {
            QueueNameCheck();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (saving || readOnly || !nameVerified) return;
            ValidationText.Text = "";
            if (!int.TryParse(CreditBox.Text.Trim(), out int creditDays))
            {
                ValidationText.Text = "Enter whole-number credit days between 0 and 365.";
                CreditBox.Focus();
                return;
            }
            // Work with a new draft so cancelling never changes the original object.
            Supplier draft = new Supplier();
            draft.SupplierId = supplier.SupplierId;
            draft.SupplierName = NameBox.Text;
            draft.ContactPerson = ContactBox.Text;
            draft.Phone = PhoneBox.Text;
            draft.Email = EmailBox.Text;
            draft.TaxRegistrationNumber = TaxBox.Text;
            draft.Address = AddressBox.Text;
            draft.DefaultCreditDays = creditDays;
            draft.Notes = NotesBox.Text;
            draft.IsActive = supplier.IsActive;
            string error = SupplierValidationService.ValidateSupplier(draft);
            if (error != "")
            {
                ValidationText.Text = error;
                return;
            }
            saving = true;
            FormBody.IsEnabled = SaveButton.IsEnabled = CancelButton.IsEnabled = false;
            SaveProgress.Visibility = Visibility.Visible;
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    if (draft.SupplierId == 0) service.AddSupplier(currentUser, draft);
                    else service.UpdateSupplier(currentUser, draft);
                });
                success = true;
            }
            catch (InvalidOperationException ex)
            {
                ValidationText.Text = ex.Message;
                // A concurrent insert may have invalidated the earlier name check.
                if (ex.Message.StartsWith("A supplier with this name already exists", StringComparison.Ordinal))
                {
                    nameVerified = false;
                    ShowFieldError(NameBox, NameError, ex.Message);
                    RetryNameButton.Visibility = Visibility.Visible;
                }
            }
            catch (Exception) { ValidationText.Text = "Unable to save supplier. Check the database connection and try again."; }
            finally
            {
                saving = false;
                FormBody.IsEnabled = CancelButton.IsEnabled = true;
                RefreshSaveState();
                SaveProgress.Visibility = Visibility.Collapsed;
            }
            if (success) DialogResult = true;
        }
    }
}
