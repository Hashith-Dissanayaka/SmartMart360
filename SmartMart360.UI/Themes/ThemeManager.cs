using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace SmartMart360.UI.Themes
{
    public class ThemeManager
    {
        private static string filePath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "theme.txt");

        public static void ChangeTheme(bool isDarkMode,
                                       bool savePreference = true)
        {
            ResourceDictionary theme = new ResourceDictionary();

            if (isDarkMode)
            {
                theme.Source = new Uri(
                    "pack://application:,,,/Themes/DarkTheme.xaml");

                ApplicationThemeManager.Apply(
                    ApplicationTheme.Dark,
                    WindowBackdropType.None);

                ApplicationAccentColorManager.Apply(
                    Color.FromRgb(37, 99, 235),
                    ApplicationTheme.Dark);

                if (savePreference)
                {
                    File.WriteAllText(filePath, "Dark");
                }
            }
            else
            {
                theme.Source = new Uri(
                    "pack://application:,,,/Themes/LightTheme.xaml");

                ApplicationThemeManager.Apply(
                    ApplicationTheme.Light,
                    WindowBackdropType.None);

                ApplicationAccentColorManager.Apply(
                    Color.FromRgb(37, 99, 235),
                    ApplicationTheme.Light);

                if (savePreference)
                {
                    File.WriteAllText(filePath, "Light");
                }
            }

            Application.Current.Resources.MergedDictionaries[0] = theme;
        }

        public static bool LoadTheme()
        {
            if (File.Exists(filePath))
            {
                return File.ReadAllText(filePath) == "Dark";
            }

            return false;
        }
    }
}