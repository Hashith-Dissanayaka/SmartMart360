using System;
using System.Text;

namespace SmartMart360.Core.Services
{
    public class PasswordService
    {
        public static string HashPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password) || Encoding.UTF8.GetByteCount(password) > 72)
            {
                throw new ArgumentException("Invalid password.");
            }

            return BCrypt.Net.BCrypt.HashPassword(password, 12);
        }

        public static bool VerifyPassword(string password, string passwordHash)
        {
            if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(passwordHash) || Encoding.UTF8.GetByteCount(password) > 72)
            {
                return false;
            }

            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
    }
}