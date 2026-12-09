using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Data.Services;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class PasswordVerificationDialog : Window
    {
        private readonly User currentUser;
        private string verifiedPassword = "";

        // The caller consumes this once, immediately before the protected operation.
        public string TakePassword()
        {
            string password = verifiedPassword;
            verifiedPassword = "";
            return password;
        }
        private readonly PasswordVerificationService verificationService = new PasswordVerificationService();

        public PasswordVerificationDialog(User user, string action)
        {
            InitializeComponent();
            currentUser = user;
            txtAction.Text = action;
            txtAccountName.Text = user.FullName;
            txtAccountDetails.Text = user.Username + " · " + user.Role;
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);
            txtPassword.PasswordChanged += PasswordFieldsChanged;
        }

        private void PasswordFieldsChanged(object sender, RoutedEventArgs e)
        {
            txtError.Text = "";
            PasswordValidationBorder.BorderBrush = Brushes.Transparent;
        }

        private void btnVerify_Click(object sender, RoutedEventArgs e)
        {
            string password = txtPassword.Password;

            if (string.IsNullOrWhiteSpace(password))
            {
                ShowError("Enter your current password.");
                return;
            }

            btnVerify.IsEnabled = false;

            try
            {
                bool verified = verificationService.VerifyCurrentPassword(currentUser, password);

                if (verified)
                {
                    verifiedPassword = password;
                    txtPassword.Password = "";
                    DialogResult = true;
                }
                else
                {
                    txtPassword.Password = "";
                    ShowError("Verification failed. Check your password or account status.");
                }
            }
            catch (Exception)
            {
                txtPassword.Password = "";
                ShowError("Unable to verify your identity. Please try again.");
            }
            finally
            {
                btnVerify.IsEnabled = true;
            }
        }

        private void ShowError(string message)
        {
            txtError.Text = message;
            PasswordValidationBorder.SetResourceReference(Border.BorderBrushProperty, "DangerColor");
            txtPassword.Focus();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            txtPassword.Focus();

            if (!SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
            DoubleAnimation scale = new DoubleAnimation(0.96, 1, TimeSpan.FromMilliseconds(220));
            CubicEase easing = new CubicEase();
            easing.EasingMode = EasingMode.EaseOut;
            scale.EasingFunction = easing;
            DialogCard.BeginAnimation(UIElement.OpacityProperty, fade);
            DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        protected override void OnClosed(EventArgs e)
        {
            txtPassword.Password = "";
            base.OnClosed(e);
        }
    }
}
