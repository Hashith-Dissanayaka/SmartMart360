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
    public enum BrandDialogMode
    {
        Add, Edit, Status, Details
    }

    public partial class BrandDialog : Window
    {
        private readonly User currentUser;
        private readonly Brand? brand;
        private readonly BrandDialogMode mode;
        private readonly BrandService service = new BrandService();
        private bool ready;
        private bool closedOrClosing;
        private bool saving;
        private bool nameValidated;
        private int validationVersion;

        private bool IsNameMode
        {
            get { return mode == BrandDialogMode.Add || mode == BrandDialogMode.Edit; }
        }

        public BrandDialog(User user, Brand? selectedBrand, BrandDialogMode dialogMode)
        {
            currentUser = user;
            brand = selectedBrand;
            mode = dialogMode;
            if (mode != BrandDialogMode.Add && brand == null)
                throw new ArgumentException("A brand is required.", nameof(selectedBrand));
            InitializeComponent();
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);
            MaxWidth = Math.Max(280, SystemParameters.WorkArea.Width - 32);
            ConfigureDialog();
            ready = true;
        }

        private void ConfigureDialog()
        {
            if (mode == BrandDialogMode.Add)
            {
                Title = "Add Brand";
                txtSubtitle.Text = "Create a new product brand.";
                btnSave.Content = "Create Brand";
                btnSave.IsDefault = true;
            }
            else if (mode == BrandDialogMode.Edit)
            {
                Title = "Edit Brand";
                txtSubtitle.Text = "Update the brand name.";
                txtName.Text = brand!.BrandName;
                btnSave.Content = "Save Changes";
                btnSave.IsDefault = true;
            }
            else
            {
                NameFields.Visibility = Visibility.Collapsed;
                DetailsCard.Visibility = Visibility.Visible;
                string status = "Inactive";
                if (brand!.IsActive) status = "Active";
                txtDetails.Text = "ID: " + brand.BrandId + "\nBrand: " + brand.BrandName;
                txtStatus.Text = "Current status: " + status;
                if (mode == BrandDialogMode.Details)
                {
                    Title = "Brand Details";
                    txtSubtitle.Text = "View brand information.";
                    txtDetails.Text += "\nCreated: " + brand.CreatedAt.ToString("dd MMM yyyy HH:mm:ss")
                        + "\nUpdated: " + brand.UpdatedAt.ToString("dd MMM yyyy HH:mm:ss");
                    btnSave.Visibility = Visibility.Collapsed;
                    btnCancel.Content = "Close";
                }
                else if (brand.IsActive)
                {
                    Title = "Deactivate Brand?";
                    txtSubtitle.Text = "Existing product links are retained. This brand cannot be selected for new products.";
                    txtStatus.Text += "\nNew status: Inactive";
                    btnSave.Content = "Deactivate";
                    btnSave.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle");
                    btnSave.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                }
                else
                {
                    Title = "Activate Brand?";
                    txtSubtitle.Text = "Make this brand available for new product selection.";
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
                NameValidationBorder.SetResourceReference(Border.BorderBrushProperty, "DangerColor");
        }

        // Version checks ignore responses for older text and for closed dialogs.
        // The database call starts only after the user stops typing for 450 ms.
        private async Task ValidateNameAsync()
        {
            int version = ++validationVersion;
            string name = txtName.Text;
            int excludeId = 0;
            if (mode == BrandDialogMode.Edit) excludeId = brand!.BrandId;
            nameValidated = false;
            btnSave.IsEnabled = false;
            btnRetry.Visibility = Visibility.Collapsed;
            txtError.Visibility = Visibility.Collapsed;
            txtValidationStatus.Visibility = Visibility.Collapsed;
            NameValidationBorder.BorderBrush = Brushes.Transparent;

            string error = BrandValidationService.ValidateBrandName(name);
            if (error != "")
            {
                ShowError(error, true);
                return;
            }

            txtValidationStatus.Text = "Checking brand name...";
            txtValidationStatus.Visibility = Visibility.Visible;
            try
            {
                await Task.Delay(450);
                if (closedOrClosing || version != validationVersion) return;
                error = await Task.Run(() => service.ValidateNameAvailability(currentUser, name, excludeId));
                if (closedOrClosing || version != validationVersion) return;
                if (error != "")
                {
                    ShowError(error, true);
                    return;
                }
                nameValidated = true;
                txtValidationStatus.Text = "Brand name is available.";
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
                ShowError("Unable to check brand name. Check the database connection and retry.", false);
                btnRetry.Visibility = Visibility.Visible;
            }
        }

        private async void btnSave_Click(object sender, RoutedEventArgs e)
        {
            if (saving || closedOrClosing || mode == BrandDialogMode.Details) return;
            if (IsNameMode && !nameValidated) return;
            string name = txtName.Text;
            if (IsNameMode)
            {
                string error = BrandValidationService.ValidateBrandName(name);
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
            btnRetry.Visibility = Visibility.Collapsed;
            txtError.Visibility = Visibility.Collapsed;
            txtValidationStatus.Text = "Saving...";
            txtValidationStatus.Visibility = Visibility.Visible;
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    if (mode == BrandDialogMode.Add)
                        service.Add(currentUser, name);
                    else if (mode == BrandDialogMode.Edit)
                        service.UpdateName(currentUser, brand!, name);
                    else if (mode == BrandDialogMode.Status)
                        service.SetStatus(currentUser, brand!, !brand!.IsActive);
                });
                success = true;
            }
            catch (InvalidOperationException ex)
            {
                bool duplicate = IsNameMode && ex.Message == "Brand name already exists.";
                ShowError(ex.Message, duplicate);
                if (IsNameMode) nameValidated = false;
                if (IsNameMode && !duplicate) btnRetry.Visibility = Visibility.Visible;
            }
            catch (Exception)
            {
                ShowError("Unable to save brand. Check the database connection and try again.", false);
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
            if (mode == BrandDialogMode.Add || mode == BrandDialogMode.Edit)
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
            else if (mode == BrandDialogMode.Status)
                btnSave.IsEnabled = true;
        }
    }
}
