using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SmartMart360.Core.Models;
using SmartMart360.Data.Services;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Users
{
    public partial class UserManagementPage : UserControl
    {
        private readonly User currentUser;
        private readonly UserManagementService service = new UserManagementService();
        private List<User> allUsers = new List<User>();
        private bool ready;
        private bool dataLoaded;

        public UserManagementPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            ready = true;
            LoadUsers();
        }

        private void LoadUsers()
        {
            try
            {
                allUsers = service.GetUsers(currentUser);
                int activeCount = 0;
                foreach (User user in allUsers)
                {
                    if (user.IsActive)
                    {
                        activeCount++;
                    }
                    if (user.UserId == currentUser.UserId)
                    {
                        currentUser.FullName = user.FullName;
                        currentUser.Username = user.Username;
                    }
                }
                txtTotalUsers.Text = allUsers.Count.ToString();
                txtActiveUsers.Text = activeCount.ToString();
                txtInactiveUsers.Text = (allUsers.Count - activeCount).ToString();
                dataLoaded = true;
                btnAddUser.IsEnabled = true;
                ApplyFilters();
            }
            catch (Exception)
            {
                allUsers.Clear();
                dataLoaded = false;
                dgUsers.ItemsSource = null;
                txtTotalUsers.Text = "—";
                txtActiveUsers.Text = "—";
                txtInactiveUsers.Text = "—";
                btnAddUser.IsEnabled = false;
                EmptyState.Visibility = Visibility.Visible;
                txtEmptyTitle.Text = "Unable to load users";
                txtEmptyMessage.Text = "Check the database connection or sign in again.";
                txtUserListStatus.Text = "Data unavailable. Use Refresh to retry.";
            }
        }

        private void FiltersChanged(object sender, RoutedEventArgs e)
        {
            if (ready && dataLoaded)
            {
                ApplyFilters();
            }
        }

        private void ApplyFilters()
        {
            string search = txtSearch.Text.Trim().ToLowerInvariant();
            string role = "All Roles";
            string status = "All Status";
            if (cmbRoleFilter.SelectedValue is string selectedRole)
            {
                role = selectedRole;
            }
            if (cmbStatusFilter.SelectedValue is string selectedStatus)
            {
                status = selectedStatus;
            }

            List<User> filteredUsers = new List<User>();
            foreach (User user in allUsers)
            {
                if (!user.FullName.ToLowerInvariant().Contains(search) &&
                    !user.Username.ToLowerInvariant().Contains(search))
                {
                    continue;
                }
                if (role != "All Roles" && user.Role != role)
                {
                    continue;
                }
                if (status == "Active" && !user.IsActive)
                {
                    continue;
                }
                if (status == "Inactive" && user.IsActive)
                {
                    continue;
                }
                filteredUsers.Add(user);
            }
            dgUsers.ItemsSource = filteredUsers;
            txtUserListStatus.Text = "Showing " + filteredUsers.Count + " of " + allUsers.Count + " users";
            if (filteredUsers.Count == 0)
            {
                txtEmptyTitle.Text = "No matching users";
                txtEmptyMessage.Text = "Try another search or filter.";
                EmptyState.Visibility = Visibility.Visible;
            }
            else
            {
                EmptyState.Visibility = Visibility.Collapsed;
            }
        }

        private void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadUsers();
        }

        private async void btnAddUser_Click(object sender, RoutedEventArgs e)
        {
            UserDialog dialog = new UserDialog(currentUser);
            if (ShowModal(dialog))
            {
                LoadUsers();
                await ShowMessage("User created successfully.", "Success");
            }
        }

        private async void btnEdit_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            User? selectedUser = button.DataContext as User;
            if (selectedUser == null)
            {
                return;
            }
            UserDialog dialog = new UserDialog(currentUser, selectedUser);
            if (ShowModal(dialog))
            {
                LoadUsers();
                await ShowMessage("User details saved successfully.", "Success");
            }
        }

        private async void btnReset_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            User? selectedUser = button.DataContext as User;
            if (selectedUser == null)
            {
                return;
            }
            ResetPasswordDialog dialog = new ResetPasswordDialog(currentUser, selectedUser);
            if (ShowModal(dialog))
            {
                LoadUsers();
                await ShowMessage("Password reset successfully.", "Success");
            }
        }

        private async void btnStatus_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            User? selectedUser = button.DataContext as User;
            if (selectedUser == null)
            {
                return;
            }
            bool activate = !selectedUser.IsActive;
            if (!activate && selectedUser.UserId == currentUser.UserId)
            {
                await ShowMessage("You cannot deactivate your own account.", "Action not allowed");
                return;
            }
            AccountStatusDialog dialog = new AccountStatusDialog(selectedUser, activate);
            if (!ShowModal(dialog))
            {
                return;
            }
            string action = "Deactivate account: " + selectedUser.Username;
            if (activate)
            {
                action = "Activate account: " + selectedUser.Username;
            }
            PasswordVerificationDialog verify = new PasswordVerificationDialog(currentUser, action);
            if (!ShowModal(verify))
            {
                return;
            }
            string adminPassword = verify.TakePassword();
            try
            {
                service.ChangeStatus(currentUser, selectedUser.UserId, activate, adminPassword);
                LoadUsers();
                await ShowMessage("Account status updated successfully.", "Success");
            }
            catch (InvalidOperationException ex)
            {
                await ShowMessage(ex.Message, "Action not allowed");
                LoadUsers();
            }
            catch (Exception)
            {
                await ShowMessage("Unable to update account status. Check the database connection.", "Unable to update account");
                LoadUsers();
            }
            finally
            {
                adminPassword = "";
            }
        }

        private void btnDetails_Click(object sender, RoutedEventArgs e)
        {
            Button button = (Button)sender;
            User? user = button.DataContext as User;
            if (user == null)
            {
                return;
            }
            AccountDetailsDialog dialog = new AccountDetailsDialog(user);
            ShowModal(dialog);
        }

        private async Task ShowMessage(string message, string title)
        {
            Window? owner = Window.GetWindow(this);
            if (owner == null)
            {
                return;
            }

            Wpf.Ui.Controls.MessageBox dialog = new Wpf.Ui.Controls.MessageBox();
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.ShowInTaskbar = false;
            dialog.Title = title;
            dialog.Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 360
            };
            dialog.CloseButtonText = "OK";
            await dialog.ShowDialogAsync();
        }

        // All dialogs use the same modal opening and background dimming logic.
        private bool ShowModal(Window dialog)
        {
            Window? owner = Window.GetWindow(this);

            if (owner == null)
            {
                return false;
            }

            dialog.Owner = owner;

            Grid? root = owner.Content as Grid;
            Border overlay = new Border();
            overlay.Background = new SolidColorBrush(Color.FromArgb(115, 0, 0, 0));

            if (root != null)
            {
                Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
                Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count));
                Panel.SetZIndex(overlay, int.MaxValue);
                root.Children.Add(overlay);
            }

            try
            {
                return dialog.ShowDialog() == true;
            }
            finally
            {
                if (root != null)
                {
                    root.Children.Remove(overlay);
                }
            }
        }
    }
}
