using System.Windows;
using Wpf.Ui.Controls;
using SmartMart360.UI.Themes;

namespace SmartMart360.UI.Views
{
    public partial class LoginWindow : FluentWindow
    {
        public LoginWindow()
        {
            InitializeComponent();

            ThemeManager.ChangeTheme(false, false);

            txtUsername.Focus();
        }

        private void btnLogin_Click(object sender, RoutedEventArgs e)
        {
            txtError.Text = "";

            if (string.IsNullOrWhiteSpace(txtUsername.Text))
            {
                txtError.Text = "Please enter your username.";
                txtUsername.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(txtPassword.Password))
            {
                txtError.Text = "Please enter your password.";
                txtPassword.Focus();
                return;
            }

            txtError.Text = "Authentication is not connected yet.";
        }
    }
}