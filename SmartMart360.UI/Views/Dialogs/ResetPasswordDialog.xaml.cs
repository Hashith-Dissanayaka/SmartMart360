using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Services;
using SmartMart360.Data.Services;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class ResetPasswordDialog : Window
    {
        private readonly User currentUser;
        private readonly User targetUser;
        private readonly UserManagementService service = new UserManagementService();

        public ResetPasswordDialog(User currentUser, User user)
        {
            InitializeComponent();

            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);

            this.currentUser = currentUser;
            targetUser = user;
            txtTargetName.Text = user.FullName;
            txtTargetDetails.Text = user.Username + " · " + user.Role;

            txtPassword.PasswordChanged += PasswordFieldsChanged;
            txtConfirmPassword.PasswordChanged += PasswordFieldsChanged;

            ValidatePasswordFields();
        }

        private void PasswordFieldsChanged(object sender, RoutedEventArgs e)
        {
            ValidatePasswordFields();
        }

        private void ValidatePasswordFields()
        {
            string password = txtPassword.Password;
            string confirmPassword = txtConfirmPassword.Password;

            // Validate the new password.
            if (password == "")
            {
                ShowFeedback(PasswordValidationBorder, txtPasswordValidation,
                    "Use at least 8 characters for new passwords.", "SecondaryTextColor");
            }
            else if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            {
                ShowFeedback(PasswordValidationBorder, txtPasswordValidation,
                    "Use at least 8 characters, not only spaces.", "DangerColor");
            }
            else if (Encoding.UTF8.GetByteCount(password) > 72)
            {
                ShowFeedback(PasswordValidationBorder, txtPasswordValidation,
                    "Password must not exceed 72 UTF-8 bytes.", "DangerColor");
            }
            else
            {
                ShowFeedback(PasswordValidationBorder, txtPasswordValidation,
                    "Password length is valid.", "SuccessColor");
            }

            // Check whether both password fields match.
            if (confirmPassword == "")
            {
                ShowFeedback(ConfirmValidationBorder, txtConfirmValidation,
                    "", "SecondaryTextColor");
            }
            else if (password == confirmPassword)
            {
                ShowFeedback(ConfirmValidationBorder, txtConfirmValidation,
                    "Passwords match.", "SuccessColor");
            }
            else
            {
                ShowFeedback(ConfirmValidationBorder, txtConfirmValidation,
                    "Passwords do not match.", "DangerColor");
            }
        }

        // Reuse the theme-aware border and message styling.
        private void ShowFeedback(Border border, TextBlock message,
            string text, string colorKey)
        {
            message.Text = text;
            message.SetResourceReference(TextBlock.ForegroundProperty, colorKey);

            if (colorKey == "SecondaryTextColor")
            {
                border.BorderBrush = Brushes.Transparent;
            }
            else
            {
                border.SetResourceReference(Border.BorderBrushProperty, colorKey);
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            txtPassword.Focus();

            if (!SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            DoubleAnimation fade = new DoubleAnimation(0, 1,
                TimeSpan.FromMilliseconds(220));

            DoubleAnimation scale = new DoubleAnimation(0.96, 1,
                TimeSpan.FromMilliseconds(220));

            CubicEase easing = new CubicEase();
            easing.EasingMode = EasingMode.EaseOut;
            scale.EasingFunction = easing;

            DialogCard.BeginAnimation(UIElement.OpacityProperty, fade);
            DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
        }

        private void btnSave_Click(object sender, RoutedEventArgs e)
        {
            txtError.Visibility = Visibility.Collapsed;
            string password = txtPassword.Password;
            string confirmPassword = txtConfirmPassword.Password;
            string error = UserValidationService.ValidatePassword(password, confirmPassword);
            if (error != "")
            {
                ShowSaveError(error);
                return;
            }

            string adminPassword = "";
            btnSave.IsEnabled = false;
            try
            {
                PasswordVerificationDialog verify = new PasswordVerificationDialog(
                    currentUser, "Reset password: " + targetUser.Username);
                verify.Owner = this;
                if (verify.ShowDialog() != true)
                {
                    return;
                }
                adminPassword = verify.TakePassword();
                service.ResetPassword(currentUser, targetUser.UserId,
                    password, confirmPassword, adminPassword);
                DialogResult = true;
            }
            catch (InvalidOperationException ex)
            {
                ShowSaveError(ex.Message);
            }
            catch (Exception)
            {
                ShowSaveError("Unable to reset the password. Check the database connection before retrying.");
            }
            finally
            {
                adminPassword = "";
                password = "";
                confirmPassword = "";
                btnSave.IsEnabled = true;
            }
        }

        private void ShowSaveError(string error)
        {
            txtError.Text = error;
            txtError.Visibility = Visibility.Visible;
        }

        protected override void OnClosed(EventArgs e)
        {
            txtPassword.Password = "";
            txtConfirmPassword.Password = "";
            base.OnClosed(e);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
