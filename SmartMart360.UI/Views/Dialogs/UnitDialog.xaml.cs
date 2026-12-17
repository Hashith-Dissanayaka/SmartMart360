using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Core.Services.Business.MasterData;
using SmartMart360.Data.Services.Business.MasterData;

namespace SmartMart360.UI.Views.Dialogs
{
    public enum UnitDialogMode
    {
        Add, Edit, Status, Details
    }

    public partial class UnitDialog : Window
    {
        private readonly User currentUser;
        private readonly Unit? unit;
        private readonly UnitDialogMode mode;
        private readonly UnitService service = new UnitService();
        private bool ready;
        private bool closedOrClosing;
        private bool saving;
        private bool nameValidated;
        private int validationVersion;

        private bool IsNameMode
        {
            get { return mode == UnitDialogMode.Add || mode == UnitDialogMode.Edit; }
        }

        public UnitDialog(User user, Unit? selectedUnit, UnitDialogMode dialogMode)
        {
            currentUser = user;
            unit = selectedUnit;
            mode = dialogMode;
            if (mode != UnitDialogMode.Add && unit == null)
                throw new ArgumentException("A unit is required.", nameof(selectedUnit));
            InitializeComponent();
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);
            MaxWidth = Math.Max(280, SystemParameters.WorkArea.Width - 32);
            ConfigureDialog();
            ready = true;
        }

        private void ConfigureDialog()
        {
            if (mode == UnitDialogMode.Add)
            {
                Title = "Add Unit";
                txtSubtitle.Text = "Create a new measurement unit.";
                btnSave.Content = "Create Unit";
                btnSave.IsDefault = true;
            }
            else if (mode == UnitDialogMode.Edit)
            {
                Title = "Edit Unit";
                txtSubtitle.Text = "Correct the unit name or symbol; do not repurpose an existing measurement. Referenced units cannot change their decimal rule.";
                txtName.Text = unit!.UnitName;
                txtSymbol.Text = unit.UnitSymbol;
                chkAllowsDecimal.IsChecked = unit.AllowsDecimal;
                btnSave.Content = "Save Changes";
                btnSave.IsDefault = true;
            }
            else
            {
                NameFields.Visibility = Visibility.Collapsed;
                DetailsCard.Visibility = Visibility.Visible;
                string status = "Inactive";
                if (unit!.IsActive) status = "Active";
                txtDetails.Text = "ID: " + unit.UnitId + "\nUnit: " + unit.UnitName
                    + "\nSymbol: " + unit.UnitSymbol;
                if (unit.AllowsDecimal) txtDetails.Text += "\nDecimal quantities allowed: Yes";
                else txtDetails.Text += "\nDecimal quantities allowed: No";
                txtStatus.Text = "Current status: " + status;
                if (mode == UnitDialogMode.Details)
                {
                    Title = "Unit Details";
                    txtSubtitle.Text = "View unit information.";
                    txtDetails.Text += "\nCreated: " + unit.CreatedAt.ToString("dd MMM yyyy HH:mm:ss")
                        + "\nUpdated: " + unit.UpdatedAt.ToString("dd MMM yyyy HH:mm:ss");
                    btnSave.Visibility = Visibility.Collapsed;
                    btnCancel.Content = "Close";
                }
                else if (unit.IsActive)
                {
                    Title = "Deactivate Unit?";
                    txtSubtitle.Text = "Only unused units can be deactivated. Inactive units cannot be selected for new products.";
                    txtStatus.Text += "\nNew status: Inactive";
                    btnSave.Content = "Deactivate";
                    btnSave.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle");
                    btnSave.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                }
                else
                {
                    Title = "Activate Unit?";
                    txtSubtitle.Text = "Make this unit available for new product selection.";
                    txtStatus.Text += "\nNew status: Active";
                    btnSave.Content = "Activate";
                }
            }
            txtTitle.Text = Title;
        }

        private async void Name_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready || !IsNameMode || saving || closedOrClosing) return;
            await ValidateNameAsync();
        }

        private async void Retry_Click(object sender, RoutedEventArgs e)
        {
            if (!saving && !closedOrClosing && IsNameMode)
                await ValidateNameAsync();
        }

        private void ShowError(string message, bool nameError)
        {
            txtValidationStatus.Visibility = Visibility.Collapsed;
            txtError.Text = message;
            txtError.Visibility = Visibility.Visible;
            if (nameError)
            {
                if (message.Contains("symbol", StringComparison.OrdinalIgnoreCase))
                    SymbolValidationBorder.SetResourceReference(Border.BorderBrushProperty, "DangerColor");
                if (message.Contains("name", StringComparison.OrdinalIgnoreCase))
                    NameValidationBorder.SetResourceReference(Border.BorderBrushProperty, "DangerColor");
            }
        }

        // Version checks ignore responses for older text and for closed dialogs.
        // The database call starts only after the user stops typing for 450 ms.
        private async Task ValidateNameAsync()
        {
            int version = ++validationVersion;
            string name = txtName.Text;
            string symbol = txtSymbol.Text;
            int excludeId = 0;
            if (mode == UnitDialogMode.Edit) excludeId = unit!.UnitId;
            nameValidated = false;
            btnSave.IsEnabled = false;
            btnRetry.Visibility = Visibility.Collapsed;
            txtError.Visibility = Visibility.Collapsed;
            txtValidationStatus.Visibility = Visibility.Collapsed;
            NameValidationBorder.BorderBrush = Brushes.Transparent;
            SymbolValidationBorder.BorderBrush = Brushes.Transparent;

            string error = UnitValidationService.ValidateUnit(name, symbol);
            if (error != "")
            {
                ShowError(error, true);
                return;
            }

            txtValidationStatus.Text = "Checking name and symbol...";
            txtValidationStatus.Visibility = Visibility.Visible;
            try
            {
                await Task.Delay(450);
                if (closedOrClosing || version != validationVersion) return;
                error = await Task.Run(() => service.ValidateAvailability(currentUser, name, symbol, excludeId));
                if (closedOrClosing || version != validationVersion) return;
                if (error != "")
                {
                    ShowError(error, true);
                    return;
                }
                nameValidated = true;
                txtValidationStatus.Text = "Unit name and symbol are available.";
                btnSave.IsEnabled = true;
            }
            catch (InvalidOperationException ex)
            {
                if (closedOrClosing || version != validationVersion) return;
                ShowError(ex.Message, false);
                btnRetry.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                if (closedOrClosing || version != validationVersion) return;
                ShowError("Unable to check unit name and symbol. Check the database connection and retry.", false);
                btnRetry.Visibility = Visibility.Visible;
            }
        }

        private async void btnSave_Click(object sender, RoutedEventArgs e)
        {
            if (saving || closedOrClosing || mode == UnitDialogMode.Details) return;
            if (IsNameMode && !nameValidated) return;
            string name = txtName.Text;
            string symbol = txtSymbol.Text;
            if (IsNameMode)
            {
                string error = UnitValidationService.ValidateUnit(name, symbol);
                if (error != "")
                {
                    nameValidated = false;
                    btnSave.IsEnabled = false;
                    ShowError(error, true);
                    return;
                }
            }

            // Prevent duplicate clicks, edits and closing while a write is running.
            saving = true;
            ++validationVersion;
            btnSave.IsEnabled = false;
            btnCancel.IsCancel = false;
            btnCancel.IsEnabled = false;
            btnClose.IsEnabled = false;
            txtName.IsEnabled = false;
            txtSymbol.IsEnabled = false;
            chkAllowsDecimal.IsEnabled = false;
            btnRetry.Visibility = Visibility.Collapsed;
            txtError.Visibility = Visibility.Collapsed;
            txtValidationStatus.Text = "Saving...";
            txtValidationStatus.Visibility = Visibility.Visible;
            bool allowsDecimal = chkAllowsDecimal.IsChecked == true;
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    if (mode == UnitDialogMode.Add)
                        service.Add(currentUser, name, symbol, allowsDecimal);
                    else if (mode == UnitDialogMode.Edit)
                        service.Update(currentUser, unit!, name, symbol, allowsDecimal);
                    else if (mode == UnitDialogMode.Status)
                        service.SetStatus(currentUser, unit!, !unit!.IsActive);
                });
                success = true;
            }
            catch (InvalidOperationException ex)
            {
                bool duplicate = IsNameMode && ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase);
                ShowError(ex.Message, duplicate);
                if (duplicate) nameValidated = false;
                // Business-rule errors may be corrected in the form (e.g. decimal flag).
                // Stale or authorization failures remain enforced on every save.
                if (IsNameMode && !duplicate) btnRetry.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                ShowError("Unable to save unit. Check the database connection and try again.", false);
                if (IsNameMode)
                {
                    nameValidated = false;
                    btnRetry.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                saving = false;
                btnCancel.IsEnabled = true;
                btnCancel.IsCancel = true;
                btnClose.IsEnabled = true;
                txtName.IsEnabled = true;
                txtSymbol.IsEnabled = true;
                chkAllowsDecimal.IsEnabled = true;
                btnSave.IsEnabled = !success && (!IsNameMode || nameValidated);
            }
            if (success) DialogResult = true;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            if (!saving) DialogResult = false;
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (saving)
            {
                e.Cancel = true;
                return;
            }
            closedOrClosing = true;
            ++validationVersion;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (mode == UnitDialogMode.Add || mode == UnitDialogMode.Edit)
                txtName.Focus();
            else btnCancel.Focus();
            if (SystemParameters.ClientAreaAnimation)
            {
                DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
                DoubleAnimation scale = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(220));
                CubicEase easing = new CubicEase();
                easing.EasingMode = EasingMode.EaseOut;
                scale.EasingFunction = easing;
                DialogCard.BeginAnimation(UIElement.OpacityProperty, fade);
                DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
                DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
            }
            if (IsNameMode)
                await ValidateNameAsync();
            else if (mode == UnitDialogMode.Status)
                btnSave.IsEnabled = true;
        }
    }
}
