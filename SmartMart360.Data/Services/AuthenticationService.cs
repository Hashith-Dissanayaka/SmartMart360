using SmartMart360.Core.Models;
using SmartMart360.Core.Services;
using SmartMart360.Data.Repositories;

namespace SmartMart360.Data.Services
{
    public class AuthenticationService
    {
        private UserRepository repository = new UserRepository();

        public User? Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                return null;
            }

            User? user = repository.GetByUsername(username.Trim());

            if (user == null)
            {
                return null;
            }

            if (!user.IsActive)
            {
                return null;
            }

            bool isPasswordCorrect = PasswordService.VerifyPassword(password, user.PasswordHash);

            if (!isPasswordCorrect)
            {
                return null;
            }

            if (user.Role != "Admin" &&
                user.Role != "Manager" &&
                user.Role != "Cashier" &&
                user.Role != "Stock Keeper")
            {
                return null;
            }

            repository.UpdateLastLogin(user.UserId);

            user.PasswordHash = "";

            return user;
        }
    }
}