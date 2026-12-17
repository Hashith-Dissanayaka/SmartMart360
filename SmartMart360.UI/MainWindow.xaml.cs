using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Path = System.Windows.Shapes.Path;
using SmartMart360.Core.Models;
using SmartMart360.Core.Services;
using SmartMart360.UI.Themes;
using SmartMart360.UI.Views.Users;
using FluentWindow = Wpf.Ui.Controls.FluentWindow;
using SmartMart360.UI.Views.Business.Products;
using SmartMart360.UI.Views.Business.Purchasing;
using SmartMart360.UI.Views.Business.MasterData;
using SmartMart360.UI.Views.Business.Inventory;
using SmartMart360.UI.Views.Business.Sales;
using SmartMart360.UI.Views.Dashboards;

namespace SmartMart360.UI
{
    public partial class MainWindow : FluentWindow
    {
        private readonly User currentUser;
        private readonly object placeholderContent;
        private bool isSidebarCollapsed = false;
        private bool isDarkMode;
        private Border? themeOverlay;
        private Button? openGroup = null;

        private Button? selectedPageButton;
        private Button? selectedPageGroup;
        private Button? highlightedButton;
        private Button? quickActionOneTarget;
        private Button? quickActionTwoTarget;

        public MainWindow(User user)
        {
            InitializeComponent();
            placeholderContent = MainContent.Content;
            currentUser = user;
            LoadUserProfile();
            LoadSavedTheme();
            ThemeRoot.SizeChanged += ThemeRoot_SizeChanged;
            ApplyRolePermissions();
            UpdateSidebarLabels();
            NavigateToPage(btnDashboard, false);
        }

        // Restore the saved dashboard theme without changing the preference file
        private void LoadSavedTheme()
        {
            isDarkMode = ThemeManager.LoadTheme();
            ThemeManager.ChangeTheme(isDarkMode, false);
            UpdateThemeButton();
        }

        // Reveal the new theme from the center of the theme button
        private void btnTheme_Click(object sender, RoutedEventArgs e)
        {
            // Ignore another theme click during the transition.
            if (themeOverlay != null)
            {
                return;
            }

            bool newTheme = !isDarkMode;

            try
            {
                if (!SystemParameters.ClientAreaAnimation ||
                    ThemeRoot.ActualWidth <= 0 || ThemeRoot.ActualHeight <= 0)
                {
                    ApplyTheme(newTheme);
                    return;
                }

                StartCircularReveal(newTheme);
            }
            catch (Exception ex)
            {
                ClearThemeOverlay();
                System.Diagnostics.Debug.WriteLine(ex);

                // Restore the last known theme if applying the new theme failed.
                try
                {
                    ThemeManager.ChangeTheme(isDarkMode, false);
                    UpdateThemeButton();
                }
                catch (Exception restoreError)
                {
                    System.Diagnostics.Debug.WriteLine(restoreError);
                }
                System.Windows.MessageBox.Show(this,
                    "Unable to change the theme. Please try again.",
                    "Smart", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Apply and save the selected theme using the existing theme manager
        private void ApplyTheme(bool darkMode)
        {
            ThemeManager.ChangeTheme(darkMode);
            isDarkMode = darkMode;
            UpdateThemeButton();
        }

        // Capture the old theme and reveal the new theme underneath it
        private void StartCircularReveal(bool newTheme)
        {
            double width = ThemeRoot.ActualWidth;
            double height = ThemeRoot.ActualHeight;

            Point center = btnTheme.TranslatePoint(
                new Point(btnTheme.ActualWidth / 2,
                          btnTheme.ActualHeight / 2),
                ThemeRoot);

            // Capture at the current display DPI.
            DpiScale dpi = VisualTreeHelper.GetDpi(ThemeRoot);

            RenderTargetBitmap snapshot = new RenderTargetBitmap(
                (int)Math.Ceiling(width * dpi.DpiScaleX),
                (int)Math.Ceiling(height * dpi.DpiScaleY),
                dpi.PixelsPerInchX,
                dpi.PixelsPerInchY,
                PixelFormats.Pbgra32);

            snapshot.Render(ThemeRoot);
            snapshot.Freeze();

            // Find the radius that reaches the farthest corner.
            double dx = Math.Max(center.X, width - center.X);
            double dy = Math.Max(center.Y, height - center.Y);
            double radius = Math.Sqrt(dx * dx + dy * dy) + 2;

            EllipseGeometry revealCircle = new EllipseGeometry(center, 0, 0);

            CombinedGeometry revealClip = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0, 0, width, height)),
                revealCircle);

            Image oldThemeImage = new Image
            {
                Source = snapshot,
                Stretch = Stretch.Fill,
                Clip = revealClip,
                IsHitTestVisible = false
            };

            // A transparent border blocks mouse clicks during the transition.
            Border overlay = new Border
            {
                Background = Brushes.Transparent,
                Child = oldThemeImage,
                ClipToBounds = true
            };

            Grid.SetRowSpan(overlay, 2);
            Panel.SetZIndex(overlay, 1000);
            themeOverlay = overlay;
            ThemeRoot.Children.Add(overlay);

            ApplyTheme(newTheme);
            ThemeRoot.UpdateLayout();

            // Resizing may already have removed this overlay.
            if (themeOverlay != overlay)
            {
                return;
            }

            DoubleAnimation radiusAnimation = new DoubleAnimation
            {
                From = 0,
                To = radius,
                Duration = TimeSpan.FromMilliseconds(550),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseInOut
                }
            };

            DoubleAnimation verticalAnimation = radiusAnimation.Clone();

            radiusAnimation.Completed += (sender, e) =>
            {
                if (themeOverlay == overlay)
                {
                    ClearThemeOverlay();
                }
            };

            revealCircle.BeginAnimation(
                EllipseGeometry.RadiusYProperty, verticalAnimation);

            revealCircle.BeginAnimation(
                EllipseGeometry.RadiusXProperty, radiusAnimation);
        }

        // Remove the temporary snapshot when the animation ends
        private void ClearThemeOverlay()
        {
            if (themeOverlay == null)
            {
                return;
            }

            ThemeRoot.Children.Remove(themeOverlay);
            themeOverlay = null;
        }

        // Discard an outdated snapshot if the window size changes
        private void ThemeRoot_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ClearThemeOverlay();
        }

        // Show the icon and tooltip for the theme that can be selected next
        private void UpdateThemeButton()
        {
            btnTheme.Content = isDarkMode ? "\uE706" : "\uE708";
            btnTheme.ToolTip = isDarkMode
                ? "Switch to light mode"
                : "Switch to dark mode";
        }

        // Confirm sign-out and return to the login window
        private async void btnLogout_Click(object sender, RoutedEventArgs e)
        {
            if (themeOverlay != null || !btnLogout.IsEnabled)
            {
                return;
            }

            btnLogout.IsEnabled = false;

            try
            {
                var dialog = new Wpf.Ui.Controls.MessageBox
                {
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    ShowInTaskbar = false,
                    Title = "Sign out?",
                    Content = "Are you sure you want to sign out of Smart?",
                    PrimaryButtonText = "Sign out",
                    PrimaryButtonAppearance = Wpf.Ui.Controls.ControlAppearance.Danger,
                    CloseButtonText = "Cancel"
                };

                var result = await dialog.ShowDialogAsync();

                if (result != Wpf.Ui.Controls.MessageBoxResult.Primary)
                {
                    return;
                }

                // Open the new login before closing the current session window.
                var loginWindow = new SmartMart360.UI.Views.LoginWindow();
                loginWindow.Show();
                Application.Current.MainWindow = loginWindow;
                Close();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);

                // LoginWindow may already have applied the light theme.
                // Restore the current workspace theme without saving it again.
                try
                {
                    ThemeManager.ChangeTheme(isDarkMode, false);
                    UpdateThemeButton();
                }
                catch (Exception restoreError)
                {
                    System.Diagnostics.Debug.WriteLine(restoreError);
                }

                System.Windows.MessageBox.Show(this,
                    "Unable to sign out. Please try again.",
                    "Smart", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btnLogout.IsEnabled = true;
            }
        }

        // Load logged-in user information
        private void LoadUserProfile()
        {
            txtFullName.Text = currentUser.FullName;
            txtFullName.ToolTip = currentUser.FullName;
            txtRole.Text = currentUser.Role;
            txtUserInitials.Text = GetInitials(currentUser.FullName);
        }

        // Generate user initials
        private string GetInitials(string fullName)
        {
            string[] names = fullName.Split(
                ' ', StringSplitOptions.RemoveEmptyEntries);

            if (names.Length == 0)
            {
                return "U";
            }

            if (names.Length == 1)
            {
                return names[0][0].ToString().ToUpperInvariant();
            }

            return $"{names[0][0]}{names[1][0]}".ToUpperInvariant();
        }

        // Check the current user's permission using the shared service
        private bool CanAccessPage(Button pageButton)
        {
            return currentUser.IsActive &&
                pageButton.Tag is string pageTitle &&
                PermissionService.CanAccess(currentUser.Role, pageTitle);
        }

        // Show only pages and groups allowed for the current user
        private void ApplyRolePermissions()
        {
            Button[] directPages =
            {
                btnDashboard, btnUserManagement, btnSmartRacks,
                btnReports, btnNotifications, btnSettings
            };

            foreach (Button pageButton in directPages)
            {
                pageButton.Visibility = CanAccessPage(pageButton)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            Button[] groups =
            {
                btnSales, btnInventory, btnPurchasing, btnFinance
            };

            foreach (Button group in groups)
            {
                Border? submenu = GetSubmenu(group);

                if (submenu?.Child is not StackPanel items)
                {
                    continue;
                }

                bool hasAllowedPage = false;

                foreach (UIElement item in items.Children)
                {
                    if (item is Button pageButton)
                    {
                        bool allowed = CanAccessPage(pageButton);

                        pageButton.Visibility = allowed
                            ? Visibility.Visible
                            : Visibility.Collapsed;

                        if (allowed)
                        {
                            hasAllowedPage = true;
                        }
                    }
                }

                SetGroupExpanded(group, false, false);

                group.Visibility = hasAllowedPage
                    ? Visibility.Visible
                    : Visibility.Collapsed;

                submenu.Visibility = group.Visibility;
            }

            openGroup = null;
            btnHeaderNotifications.Visibility = btnNotifications.Visibility;
            ConfigureQuickActions();
        }

        // Reuse the two existing shortcut buttons for each role
        private void ConfigureQuickActions()
        {
            quickActionOneTarget = null;
            quickActionTwoTarget = null;
            btnQuickReports.Visibility = Visibility.Collapsed;
            btnQuickProducts.Visibility = Visibility.Collapsed;

            switch (currentUser.Role)
            {
                case "Admin":
                    quickActionOneTarget = ConfigureQuickAction(
                        btnQuickReports, btnUserManagement, "Manage users");
                    quickActionTwoTarget = ConfigureQuickAction(
                        btnQuickProducts, btnReports, "System activity");
                    break;

                case "Manager":
                    quickActionOneTarget = ConfigureQuickAction(
                        btnQuickReports, btnReports, "View reports");
                    quickActionTwoTarget = ConfigureQuickAction(
                        btnQuickProducts, btnProducts, "Manage products");
                    break;

                case "Cashier":
                    quickActionOneTarget = ConfigureQuickAction(
                        btnQuickReports, btnPointOfSale, "Open POS");
                    quickActionTwoTarget = ConfigureQuickAction(
                        btnQuickProducts, btnCashierShifts, "My shift");
                    break;

                case "Stock Keeper":
                    quickActionOneTarget = ConfigureQuickAction(
                        btnQuickReports, btnGoodsReceivedNotes, "Receive stock");
                    quickActionTwoTarget = ConfigureQuickAction(
                        btnQuickProducts, btnSmartRacks, "Manage racks");
                    break;
            }
        }

        // Assign an allowed page to a shortcut
        private Button? ConfigureQuickAction(
            Button shortcut, Button target, string label)
        {
            bool allowed = CanAccessPage(target);
            shortcut.Content = "+  " + label;
            shortcut.ToolTip = label;
            shortcut.Visibility = allowed
                ? Visibility.Visible
                : Visibility.Collapsed;

            return allowed ? target : null;
        }

        // Sidebar toggle button
        private void btnSidebarToggle_Click(object sender, RoutedEventArgs e)
        {
            isSidebarCollapsed = !isSidebarCollapsed;

            if (isSidebarCollapsed)
            {
                // Stop any running submenu animations before collapsing.
                SetGroupExpanded(btnSales, false, false);
                SetGroupExpanded(btnInventory, false, false);
                SetGroupExpanded(btnPurchasing, false, false);
                SetGroupExpanded(btnFinance, false, false);
                openGroup = null;
            }

            UpdateSidebarLabels();
            AnimateSidebar(isSidebarCollapsed ? 64 : 210);
            RefreshNavigationSelection();
        }

        // Update sidebar layout and label visibility
        private void UpdateSidebarLabels()
        {
            Visibility labelVisibility = isSidebarCollapsed
                ? Visibility.Collapsed
                : Visibility.Visible;

            SidebarPanel.Padding = isSidebarCollapsed
                ? new Thickness(8)
                : new Thickness(12, 8, 12, 8);

            BrandPanel.HorizontalAlignment = isSidebarCollapsed
                ? HorizontalAlignment.Center
                : HorizontalAlignment.Left;

            BrandPanel.Margin = isSidebarCollapsed
                ? new Thickness(0)
                : new Thickness(4, 0, 4, 0);

            BrandTextPanel.Visibility = labelVisibility;
            txtWorkspace.Visibility = labelVisibility;
            QuickActionsPanel.Visibility = !isSidebarCollapsed &&
                (quickActionOneTarget != null || quickActionTwoTarget != null)
                ? Visibility.Visible
                : Visibility.Collapsed;

            Button[] navigationButtons =
            {
                btnDashboard, btnUserManagement, btnSales, btnInventory, btnSmartRacks,
                btnPurchasing, btnFinance, btnReports, btnNotifications,
                btnSettings, btnLogout
            };

            foreach (Button button in navigationButtons)
            {
                button.Padding = isSidebarCollapsed
                    ? new Thickness(0)
                    : new Thickness(8, 0, 8, 0);

                if (button.Content is Grid groupContent)
                {
                    // Group buttons contain an icon, a label and an arrow.
                    button.HorizontalContentAlignment = isSidebarCollapsed
                        ? HorizontalAlignment.Center
                        : HorizontalAlignment.Stretch;

                    groupContent.Children[1].Visibility = labelVisibility;
                    groupContent.Children[2].Visibility = labelVisibility;
                }
                else if (button.Content is StackPanel panel)
                {
                    // Regular buttons contain only an icon and a label.
                    button.HorizontalContentAlignment = isSidebarCollapsed
                        ? HorizontalAlignment.Center
                        : HorizontalAlignment.Left;

                    panel.Children[1].Visibility = labelVisibility;
                }
            }

            btnSidebarToggle.ToolTip = isSidebarCollapsed
                ? "Expand sidebar"
                : "Collapse sidebar";
        }

        // Handle clicks on expandable navigation groups
        private void NavigationGroup_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button clickedButton ||
                clickedButton.Visibility != Visibility.Visible)
            {
                return;
            }

            if (openGroup == clickedButton)
            {
                CloseOpenGroup(true);
                RefreshNavigationSelection();
                return;
            }

            OpenNavigationGroup(clickedButton);
        }

        // Open a group from the sidebar or a quick action
        private void OpenNavigationGroup(Button groupButton)
        {
            if (groupButton.Visibility != Visibility.Visible)
            {
                return;
            }

            if (isSidebarCollapsed)
            {
                isSidebarCollapsed = false;
                UpdateSidebarLabels();
                AnimateSidebar(210);
            }

            if (openGroup != groupButton)
            {
                CloseOpenGroup(true);
                openGroup = groupButton;
                SetGroupExpanded(groupButton, true, true);
            }

            RefreshNavigationSelection();
        }

        // Handle all page navigation buttons
        private void PageNavigation_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button pageButton)
            {
                NavigateToPage(pageButton);
            }
        }

        // Find the parent group of a submenu page
        private Button? GetPageGroup(Button pageButton)
        {
            Button[] groups =
            {
                btnSales, btnInventory, btnPurchasing, btnFinance
            };

            foreach (Button group in groups)
            {
                Border? submenu = GetSubmenu(group);

                if (submenu?.Child is StackPanel items &&
                    items.Children.Contains(pageButton))
                {
                    return group;
                }
            }

            return null;
        }

        // Select a page and update its placeholder content
        private void NavigateToPage(Button pageButton, bool animate = true)
        {
            if (pageButton.Tag is not string pageTitle)
            {
                return;
            }

            // Check permissions before changing the selected page or opening its group.
            if (!CanAccessPage(pageButton))
            {
                System.Windows.MessageBox.Show(this,
                    "You do not have permission to open this page.",
                    "Access denied", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            Button? parentGroup = GetPageGroup(pageButton);

            if (parentGroup == null)
            {
                CloseOpenGroup(true);
            }
            else
            {
                OpenNavigationGroup(parentGroup);
            }

            bool pageChanged = selectedPageButton != pageButton;

            selectedPageButton = pageButton;
            selectedPageGroup = parentGroup;

            RefreshNavigationSelection();

            if (!pageChanged)
            {
                return;
            }

            txtPageTitle.Text = "Workspace / " + pageTitle;
            txtPageTitle.ToolTip = txtPageTitle.Text;

            ShowPage(pageTitle);

            if (animate)
            {
                AnimatePageTransition();
            }
        }

        // Highlight the active page or its parent when the group is closed
        private void RefreshNavigationSelection()
        {
            if (highlightedButton != null)
            {
                highlightedButton.ClearValue(Control.BackgroundProperty);
            }

            highlightedButton = selectedPageButton;

            if (selectedPageGroup != null &&
                (isSidebarCollapsed || openGroup != selectedPageGroup))
            {
                highlightedButton = selectedPageGroup;
            }

            if (highlightedButton != null)
            {
                highlightedButton.SetResourceReference(
                    Control.BackgroundProperty, "SelectedColor");
            }
        }

        // Reuse the placeholder until real module pages are implemented
        private void ShowPage(string pageTitle)
        {

            if (pageTitle == "Goods Received Notes")
            {
                MainContent.Content =
                    new SmartMart360.UI.Views.Business.Purchasing
                        .GoodsReceivedNotesPage(currentUser);

                return;
            }

            if (pageTitle == "Products")
            {
                MainContent.Content =
                    new ProductManagementPage(currentUser);

                return;
            }

            if (pageTitle == "Categories")
            {
                MainContent.Content = new CategoryPage(currentUser);
                return;
            }

            if (pageTitle == "Brands")
            {
                MainContent.Content = new BrandPage(currentUser);
                return;
            }

            if (pageTitle == "Units")
            {
                MainContent.Content = new UnitPage(currentUser);
                return;
            }

            // START: DEV02-004  EXPENSES TEST ROUTE

            if (pageTitle == "Expenses")
            {
                MainContent.Content =
                    new SmartMart360.UI.Views.Business.Finance
                        .ExpensesPage(currentUser);

                return;
            }


            if (pageTitle == "Suppliers")
            {
                MainContent.Content = new SupplierManagementPage(currentUser);
                return;
            }

            if (pageTitle == "Purchase Orders")
            {
                MainContent.Content = new PurchaseOrderManagementPage(currentUser);
                return;
            }

            if (pageTitle == "Supplier Payments")
            {
                MainContent.Content =
                    new SupplierPaymentsPage(currentUser);

                return;
            }

            // Load the real user management interface after navigation authorization.
            if (pageTitle == "User Management")
            {
                MainContent.Content = new UserManagementPage(currentUser);
                return;
            }

            if (pageTitle == "Warehouse" ||
                pageTitle == "Stock Batches" ||
                pageTitle == "Stock Movements" ||
                pageTitle == "Expiry Management" ||
                pageTitle == "Batch Recall")
            {
                MainContent.Content =
                    new WarehousePage(currentUser, pageTitle);

                return;
            }


            if (pageTitle == "Smart Racks")
            {
                MainContent.Content = new SmartRacksPage(currentUser);
                return;
            }

            if (pageTitle == "Point of Sale" ||
                pageTitle == "Sales History" ||
                pageTitle == "Returns & Refunds" ||
                pageTitle == "Cashier Shifts")
            {
                MainContent.Content =
                    new PosPage(currentUser, pageTitle);

                return;
            }

            if (pageTitle == "Dashboard" &&
                currentUser.Role == "Manager")
            {
                MainContent.Content =
                    new ManagerDashboard(currentUser);

                return;
            }

            // Restore the original placeholder for pages not implemented yet.
            MainContent.Content = placeholderContent;

            if (pageTitle == "Dashboard")
            {
                ShowRoleDashboard();
                return;
            }

            txtPlaceholderTitle.Text = pageTitle;
            txtPlaceholderMessage.Text = "This module is under development.";
            txtPlaceholderIcon.Text = "\uE9F9";
        }

        // Show the dashboard placeholder for the logged-in role
        private void ShowRoleDashboard()
        {
            switch (currentUser.Role)
            {
                case "Admin":
                    txtPlaceholderTitle.Text = "System Administration";
                    txtPlaceholderMessage.Text =
                        "Users, accounts and system activity will appear here.";
                    txtPlaceholderIcon.Text = "\uE716";
                    break;

                case "Manager":
                    txtPlaceholderTitle.Text = "Business Overview";
                    txtPlaceholderMessage.Text =
                        "Sales, profit and business performance will appear here.";
                    txtPlaceholderIcon.Text = "\uE9D2";
                    break;

                case "Cashier":
                    txtPlaceholderTitle.Text = "Cashier Workspace";
                    txtPlaceholderMessage.Text =
                        "POS, transactions and shift information will appear here.";
                    txtPlaceholderIcon.Text = "\uE7BF";
                    break;

                case "Stock Keeper":
                    txtPlaceholderTitle.Text = "Inventory Overview";
                    txtPlaceholderMessage.Text =
                        "Stock, racks and expiry information will appear here.";
                    txtPlaceholderIcon.Text = "\uE7B8";
                    break;

                default:
                    txtPlaceholderTitle.Text = "Access unavailable";
                    txtPlaceholderMessage.Text = "No dashboard is available for this role.";
                    txtPlaceholderIcon.Text = "\uE9F9";
                    break;
            }
        }

        // Fade in the main content when the selected page changes
        private void AnimatePageTransition()
        {
            MainContent.BeginAnimation(UIElement.OpacityProperty, null);
            MainContent.Opacity = 1;

            DoubleAnimation animation = new DoubleAnimation();
            animation.From = 0.25;
            animation.To = 1;
            animation.Duration = TimeSpan.FromMilliseconds(200);
            animation.EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            };
            animation.FillBehavior = FillBehavior.Stop;

            MainContent.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        // Quick actions use the same navigation method
        private void btnQuickReports_Click(object sender, RoutedEventArgs e)
        {
            if (quickActionOneTarget != null)
            {
                NavigateToPage(quickActionOneTarget);
            }
        }

        private void btnQuickProducts_Click(object sender, RoutedEventArgs e)
        {
            if (quickActionTwoTarget != null)
            {
                NavigateToPage(quickActionTwoTarget);
            }
        }

        // Open notifications from the header
        private void btnHeaderNotifications_Click(object sender, RoutedEventArgs e)
        {
            NavigateToPage(btnNotifications);
        }

        // Find the submenu that belongs to a group button
        private Border? GetSubmenu(Button button)
        {
            switch (button.Name)
            {
                case "btnSales":
                    return SalesSubmenu;
                case "btnInventory":
                    return InventorySubmenu;
                case "btnPurchasing":
                    return PurchasingSubmenu;
                case "btnFinance":
                    return FinanceSubmenu;
                default:
                    return null;
            }
        }

        // Close the currently open group
        private void CloseOpenGroup(bool animate)
        {
            if (openGroup == null)
            {
                return;
            }

            SetGroupExpanded(openGroup, false, animate);
            openGroup = null;
        }

        // Change submenu height and arrow direction
        private void SetGroupExpanded(Button button, bool expand, bool animate)
        {
            Border? submenu = GetSubmenu(button);

            if (submenu == null || submenu.Child is not StackPanel items)
            {
                return;
            }

            // Count only permitted items, not all items in the submenu.
            int visibleCount = 0;

            foreach (UIElement item in items.Children)
            {
                if (item.Visibility == Visibility.Visible)
                {
                    visibleCount++;
                }
            }

            double targetHeight = expand ? visibleCount * 32.0 : 0;
            submenu.IsEnabled = expand;

            if (button.Content is Grid groupContent &&
                groupContent.Children[2] is Path arrow)
            {
                arrow.RenderTransform = new RotateTransform(expand ? 90 : 0);
            }

            if (animate)
            {
                AnimateSubmenu(submenu, targetHeight);
            }
            else
            {
                submenu.BeginAnimation(FrameworkElement.HeightProperty, null);
                submenu.Height = targetHeight;
            }
        }

        // Animate submenu height
        private void AnimateSubmenu(Border submenu, double targetHeight)
        {
            double startHeight = submenu.Height;
            submenu.BeginAnimation(FrameworkElement.HeightProperty, null);
            submenu.Height = targetHeight;

            DoubleAnimation animation = new DoubleAnimation();
            animation.From = startHeight;
            animation.To = targetHeight;
            animation.Duration = TimeSpan.FromMilliseconds(200);
            animation.EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseInOut
            };
            animation.FillBehavior = FillBehavior.Stop;

            submenu.BeginAnimation(FrameworkElement.HeightProperty, animation);
        }

        // Animate sidebar width
        private void AnimateSidebar(double targetWidth)
        {
            double startWidth = SidebarPanel.Width;
            SidebarPanel.BeginAnimation(FrameworkElement.WidthProperty, null);
            SidebarPanel.Width = targetWidth;

            DoubleAnimation animation = new DoubleAnimation();
            animation.From = startWidth;
            animation.To = targetWidth;
            animation.Duration = TimeSpan.FromMilliseconds(250);
            animation.EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseInOut
            };
            animation.FillBehavior = FillBehavior.Stop;

            SidebarPanel.BeginAnimation(FrameworkElement.WidthProperty, animation);
        }
    }
}
