using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SmartMart360.Core.Models;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class AccountDetailsDialog : Window
    {
        public AccountDetailsDialog(User user)
        {
            InitializeComponent();
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);

            txtName.Text = user.FullName;
            txtHandle.Text = "@" + user.Username;
            txtInitials.Text = GetInitials(user.FullName);
            txtUserId.Text = user.UserId.ToString();
            txtRole.Text = user.Role;
            txtUsername.Text = user.Username;
            txtCreated.Text = FormatDate(user.CreatedAt);
            txtUpdated.Text = FormatDate(user.UpdatedAt);
            txtLastLogin.Text = "Never";
            if (user.LastLogin.HasValue)
            {
                txtLastLogin.Text = FormatDate(user.LastLogin.Value);
            }

            if (user.IsActive)
            {
                txtStatus.Text = "Active account";
                txtStatus.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
                StatusDot.SetResourceReference(Shape.FillProperty, "SuccessColor");
            }
            else
            {
                txtStatus.Text = "Inactive account";
                txtStatus.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextColor");
                StatusDot.SetResourceReference(Shape.FillProperty, "SecondaryTextColor");
            }
        }

        private string GetInitials(string name)
        {
            string[] words = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string initials = "";
            foreach (string word in words)
            {
                initials += word[0];
                if (initials.Length == 2)
                {
                    break;
                }
            }
            if (initials == "")
            {
                return "U";
            }
            return initials.ToUpperInvariant();
        }

        private string FormatDate(DateTime value)
        {
            if (value == DateTime.MinValue)
            {
                return "Not recorded";
            }
            return value.ToString("dd MMM yyyy HH:mm");
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            btnClose.Focus();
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
            Close();
        }
    }
}
