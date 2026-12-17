using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Core.Services.Business.MasterData;
using SmartMart360.Data.Services.Business.MasterData;

namespace SmartMart360.UI.Views.Dialogs.Business.MasterData
{
    public enum CategoryDialogMode
    {
        Add, Edit, Status, Details
    }

    public partial class CategoryDialog : Window
    {
        private readonly User currentUser;
        private readonly Category? category;
        private readonly CategoryDialogMode mode;
        private readonly CategoryService service = new CategoryService();
        private bool ready;

        public CategoryDialog(User user, Category? selectedCategory, CategoryDialogMode dialogMode)
        {
            currentUser = user;
            category = selectedCategory;
            mode = dialogMode;
            if (mode != CategoryDialogMode.Add && category == null)
                throw new ArgumentException("A category is required.", nameof(selectedCategory));
            InitializeComponent();
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 32);
            MaxWidth = Math.Max(280, SystemParameters.WorkArea.Width - 32);
            ConfigureDialog();
            ready = true;
        }

        private void ConfigureDialog()
        {
            if (mode == CategoryDialogMode.Add)
            {
                Title = "Add Category";
                txtSubtitle.Text = "Create a new product category.";
                btnSave.Content = "Create Category";
                btnSave.IsDefault = true;
            }
            else if (mode == CategoryDialogMode.Edit)
            {
                Title = "Edit Category";
                txtSubtitle.Text = "Update the category name.";
                txtName.Text = category!.CategoryName;
                btnSave.Content = "Save Changes";
                btnSave.IsDefault = true;
            }
            else
            {
                NameFields.Visibility = Visibility.Collapsed;
                DetailsCard.Visibility = Visibility.Visible;
                string status = "Inactive";
                if (category!.IsActive) status = "Active";
                txtDetails.Text = "ID: " + category.CategoryId + "\nCategory: " + category.CategoryName;
                txtStatus.Text = "Current status: " + status;
                if (mode == CategoryDialogMode.Details)
                {
                    Title = "Category Details";
                    txtSubtitle.Text = "View category information.";
                    txtDetails.Text += "\nCreated: " + category.CreatedAt.ToString("dd MMM yyyy HH:mm:ss")
                        + "\nUpdated: " + category.UpdatedAt.ToString("dd MMM yyyy HH:mm:ss");
                    btnSave.Visibility = Visibility.Collapsed;
                    btnCancel.Content = "Close";
                }
                else if (category.IsActive)
                {
                    Title = "Deactivate Category?";
                    txtSubtitle.Text = "Existing product links are retained. This category cannot be selected for new products.";
                    txtStatus.Text += "\nNew status: Inactive";
                    btnSave.Content = "Deactivate";
                    btnSave.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle");
                    btnSave.SetResourceReference(Control.ForegroundProperty, "DangerColor");
                }
                else
                {
                    Title = "Activate Category?";
                    txtSubtitle.Text = "Make this category available for new product selection.";
                    txtStatus.Text += "\nNew status: Active";
                    btnSave.Content = "Activate";
                }
            }
            txtTitle.Text = Title;
        }

        private void Name_Changed(object sender, TextChangedEventArgs e)
        {
            if (!ready) return;
            txtError.Visibility = Visibility.Collapsed;
            NameValidationBorder.BorderBrush = Brushes.Transparent;
        }

        private void ShowError(string message, bool nameError)
        {
            txtError.Text = message;
            txtError.Visibility = Visibility.Visible;
            if (nameError)
            {
                NameValidationBorder.SetResourceReference(Border.BorderBrushProperty, "DangerColor");
                txtName.Focus();
            }
        }

        private void btnSave_Click(object sender, RoutedEventArgs e)
        {
            if (mode == CategoryDialogMode.Details) return;
            bool nameMode = mode == CategoryDialogMode.Add || mode == CategoryDialogMode.Edit;
            if (nameMode)
            {
                string error = CategoryValidationService.ValidateCategoryName(txtName.Text);
                if (error != "")
                {
                    ShowError(error, true);
                    return;
                }
            }
            try
            {
                if (mode == CategoryDialogMode.Add)
                    service.Add(currentUser, txtName.Text);
                else if (mode == CategoryDialogMode.Edit)
                    service.UpdateName(currentUser, category!.CategoryId, txtName.Text);
                else if (mode == CategoryDialogMode.Status)
                    service.SetStatus(currentUser, category!.CategoryId, !category.IsActive);
                DialogResult = true;
            }
            catch (InvalidOperationException ex)
            {
                ShowError(ex.Message, nameMode && ex.Message == "Category name already exists.");
            }
            catch (Exception)
            {
                ShowError("Unable to save category. Check the database connection and try again.", false);
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (mode == CategoryDialogMode.Add || mode == CategoryDialogMode.Edit)
                txtName.Focus();
            else btnCancel.Focus();
            if (!SystemParameters.ClientAreaAnimation) return;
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
