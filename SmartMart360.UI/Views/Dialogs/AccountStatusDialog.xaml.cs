using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class AccountStatusDialog : Window
    {
        public AccountStatusDialog(User? user, bool activate)
        {
            InitializeComponent();

            // Null is used only for the temporary UI preview.
            if (user == null)
            {
                txtTargetName.Text = "Preview only";
                txtTargetDetails.Text = "No account selected. No database changes.";
            }
            else
            {
                txtTargetName.Text = user.FullName;
                txtTargetDetails.Text = user.Username + " · " + user.Role;
            }

            if (activate)
            {
                Title = "Activate Account";
                txtTitle.Text = "Activate Account?";
                txtSubtitle.Text = "Restore access to this user account.";
                txtStatusIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.PersonAvailable24;
                txtStatusIcon.SetResourceReference(Control.ForegroundProperty, "SuccessColor");
                txtNewStatus.Text = "Active";
                txtNewStatus.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
                txtDescription.Text = "This user can sign in again with valid credentials.";
                btnConfirm.Content = "Activate";
                btnConfirm.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButtonStyle");
            }
            else
            {
                Title = "Deactivate Account";
                txtTitle.Text = "Deactivate Account?";
                txtSubtitle.Text = "Disable access to this user account.";
                txtStatusIcon.Symbol = Wpf.Ui.Controls.SymbolRegular.PersonProhibited24;
                txtStatusIcon.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                txtNewStatus.Text = "Inactive";
                txtNewStatus.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                txtDescription.Text = "This user will not be able to sign in. Existing account records will be retained.";
                btnConfirm.Content = "Deactivate";
                btnConfirm.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                btnConfirm.SetResourceReference(Control.BorderBrushProperty, "DangerColor");
            }

            bool isCurrentlyActive;

            if (user == null)
            {
                isCurrentlyActive = !activate;
            }
            else
            {
                isCurrentlyActive = user.IsActive;
            }

            if (isCurrentlyActive)
            {
                txtCurrentStatus.Text = "Active";
                txtCurrentStatus.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
            }
            else
            {
                txtCurrentStatus.Text = "Inactive";
                txtCurrentStatus.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor");
            }

            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);
        }

        private void btnConfirm_Click(object sender, RoutedEventArgs e)
        {
            // Confirmation only. The caller must verify identity and permissions.
            DialogResult = true;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            btnCancel.Focus();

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
    }
}
