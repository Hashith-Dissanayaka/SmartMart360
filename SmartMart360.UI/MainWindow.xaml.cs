using System.Windows;
using SmartMart360.UI.Themes;

namespace SmartMart360.UI
{
    public partial class MainWindow : Window
    {
        private bool isDarkMode = false;

        public MainWindow()
        {
            InitializeComponent();

            isDarkMode = ThemeManager.LoadTheme();

            ThemeManager.ChangeTheme(isDarkMode);

            UpdateButton();
        }

        private void btnTheme_Click(object sender, RoutedEventArgs e)
        {
            isDarkMode = !isDarkMode;

            ThemeManager.ChangeTheme(isDarkMode);

            UpdateButton();
        }

        private void UpdateButton()
        {
            if (isDarkMode)
            {
                btnTheme.Content = "Light Mode";
            }
            else
            {
                btnTheme.Content = "Dark Mode";
            }
        }
    }
}