using System.Text;

namespace SmartMart360.Core.Services
{
    public static class UserValidationService
    {
        public static string ValidateUserDetails(
            string? fullName, string? username, string? role)
        {
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return "Full name is required.";
            }

            if (fullName.Trim().Length > 100)
            {
                return "Full name must not exceed 100 characters.";
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                return "Username is required.";
            }

            if (username.Trim().Length > 50)
            {
                return "Username must not exceed 50 characters.";
            }

            if (role != "Admin" && role != "Manager" &&
                role != "Cashier" && role != "Stock Keeper")
            {
                return "Select a valid role.";
            }

            return "";
        }

        public static string ValidatePassword(
            string? password, string? confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                return "Password is required.";
            }

            if (password.Length < 8)
            {
                return "Password must contain at least 8 characters.";
            }

            if (Encoding.UTF8.GetByteCount(password) > 72)
            {
                return "Password must not exceed 72 UTF-8 bytes.";
            }

            if (string.IsNullOrEmpty(confirmPassword))
            {
                return "Confirm password is required.";
            }

            if (password != confirmPassword)
            {
                return "Passwords do not match.";
            }

            return "";
        }
    }
}
