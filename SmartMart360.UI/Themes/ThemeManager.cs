using System;
using System.IO;
using System.Windows;

namespace SmartMart360.UI.Themes
{
    public class ThemeManager
    {
        private static string filePath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "theme.txt");

        public static void ChangeTheme(bool isDarkMode)
        {
            ResourceDictionary theme = new ResourceDictionary();

            if (isDarkMode)
            {
                theme.Source = new Uri(
                    "pack://application:,,,/Themes/DarkTheme.xaml");

                File.WriteAllText(filePath, "Dark");
            }
            else
            {
                theme.Source = new Uri(
                    "pack://application:,,,/Themes/LightTheme.xaml");

                File.WriteAllText(filePath, "Light");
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