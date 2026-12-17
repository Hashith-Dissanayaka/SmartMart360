using System;
using System.Windows;
using Wpf.Ui.Controls;
using SmartMart360.UI.Themes;
using SmartMart360.Core.Models;
using SmartMart360.Data.Services;

namespace SmartMart360.UI.Views
{
    public partial class LoginWindow : FluentWindow
    {
        private AuthenticationService auth =
            new AuthenticationService();


        public LoginWindow()
        {
            InitializeComponent();

            ThemeManager.ChangeTheme(false, false);

            txtUsername.Focus();
        }


        private void btnLogin_Click(
            object sender,
            RoutedEventArgs e)
        {
            txtError.Text = "";

            string username = txtUsername.Text.Trim();

            string password = txtPassword.Password;


            if (string.IsNullOrWhiteSpace(username))
            {
                txtError.Text =
                    "Please enter your username.";

                txtUsername.Focus();

                return;
            }


            if (string.IsNullOrWhiteSpace(password))
            {
                txtError.Text =
                    "Please enter your password.";

                txtPassword.Focus();

                return;
            }


            try
            {
                User? user = auth.Login(
                    username,
                    password);

                if (user == null)
                {
                    txtError.Text =
                        "Invalid username or password.";

                    return;
                }

                txtPassword.Password = "";

                MainWindow mainWindow =
                    new MainWindow(user);

                Application.Current.MainWindow =
                    mainWindow;

                mainWindow.Show();

                Close();
            }
            catch (Exception)
            {
                txtError.Text =
                    "Unable to sign in. Please try again.";
            }
        }
    }
}