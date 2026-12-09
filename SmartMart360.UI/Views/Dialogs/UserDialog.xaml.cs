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
    public partial class UserDialog : Window
    {
        private readonly bool isEditMode;
        private readonly User currentUser;
        private readonly User? selectedUser;
        private readonly UserManagementService service = new UserManagementService();

        public UserDialog(User currentUser, User? user = null)
        {
            InitializeComponent();

            this.currentUser = currentUser;
            selectedUser = user;
            isEditMode = user != null;

            // Keep the form within the available primary screen height.
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);

            if (user != null)
            {
                Title = "Edit User";
                txtDialogTitle.Text = "Edit User";
                txtDialogSubtitle.Text = "Update staff account details.";
                txtFullName.Text = user.FullName;
                txtUsername.Text = user.Username;
                cmbRole.SelectedValue = user.Role;
                if (user.UserId == currentUser.UserId)
                {
                    cmbRole.IsEnabled = false;
                }
                PasswordFields.Visibility = Visibility.Collapsed;
                btnSave.Content = "Save Changes";
            }

            // Connect events after all controls have been initialized.
            txtFullName.TextChanged += FullNameChanged;
            txtFullName.LostFocus += FullNameChanged;
            txtUsername.TextChanged += UsernameChanged;
            txtUsername.LostFocus += UsernameChanged;
            txtPassword.PasswordChanged += PasswordFieldsChanged;
            txtConfirmPassword.PasswordChanged += PasswordFieldsChanged;

            ValidatePasswordFields();
        }

        // Apply the same theme-aware feedback to every input field.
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

        // Validate the full name when typing or leaving the field.
        private void FullNameChanged(object sender, RoutedEventArgs e)
        {
            string fullName = txtFullName.Text.Trim();

            if (fullName == "" || fullName.Length > 100)
            {
                ShowFeedback(FullNameValidationBorder, txtFullNameValidation,
                    "Full name is required (maximum 100 characters).", "DangerColor");
            }
            else
            {
                ShowFeedback(FullNameValidationBorder, txtFullNameValidation,
                    "", "SecondaryTextColor");
            }
        }

        // Validate the username when typing or leaving the field.
        private void UsernameChanged(object sender, RoutedEventArgs e)
        {
            string username = txtUsername.Text.Trim();

            if (username == "" || username.Length > 50)
            {
                ShowFeedback(UsernameValidationBorder, txtUsernameValidation,
                    "Username is required (maximum 50 characters).", "DangerColor");
            }
            else
            {
                ShowFeedback(UsernameValidationBorder, txtUsernameValidation,
                    "", "SecondaryTextColor");
            }
        }

        private void PasswordFieldsChanged(object sender, RoutedEventArgs e)
        {
            ValidatePasswordFields();
        }

        private void ValidatePasswordFields()
        {
            // Passwords are not edited in Edit User mode.
            if (isEditMode)
            {
                return;
            }

            string password = txtPassword.Password;
            string confirmPassword = txtConfirmPassword.Password;

            // Check the new password.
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

            // Compare the two password fields.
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

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            txtFullName.Focus();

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
            string fullName = txtFullName.Text.Trim();
            string username = txtUsername.Text.Trim();
            string role = "";
            if (cmbRole.SelectedValue is string selectedRole)
            {
                role = selectedRole;
            }
            string error = UserValidationService.ValidateUserDetails(fullName, username, role);
            if (error != "")
            {
                ShowSaveError(error);
                return;
            }

            string password = "";
            string confirmPassword = "";
            if (!isEditMode)
            {
                password = txtPassword.Password;
                confirmPassword = txtConfirmPassword.Password;
                error = UserValidationService.ValidatePassword(password, confirmPassword);
                if (error != "")
                {
                    ShowSaveError(error);
                    return;
                }
            }

            string adminPassword = "";
            btnSave.IsEnabled = false;
            try
            {
                bool requiresPassword = !isEditMode;
                string action = "Create user: " + username;
                if (selectedUser != null)
                {
                    requiresPassword = selectedUser.Username != username || selectedUser.Role != role;
                    action = "Change username or role: " + selectedUser.Username;
                }
                if (requiresPassword)
                {
                    PasswordVerificationDialog verify = new PasswordVerificationDialog(currentUser, action);
                    verify.Owner = this;
                    if (verify.ShowDialog() != true)
                    {
                        return;
                    }
                    adminPassword = verify.TakePassword();
                }

                if (selectedUser == null)
                {
                    service.AddUser(currentUser, fullName, username, role,
                        password, confirmPassword, adminPassword);
                }
                else
                {
                    service.UpdateUser(currentUser, selectedUser.UserId,
                        fullName, username, role, adminPassword);
                }
                DialogResult = true;
            }
            catch (InvalidOperationException ex)
            {
                ShowSaveError(ex.Message);
            }
            catch (Exception)
            {
                ShowSaveError("Unable to save the account. Check the database connection and refresh before retrying.");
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
