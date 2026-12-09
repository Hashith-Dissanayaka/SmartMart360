using SmartMart360.Core.Models;
using SmartMart360.Core.Services;
using SmartMart360.Data.Repositories;

namespace SmartMart360.Data.Services
{
    public class PasswordVerificationService
    {
        private readonly UserRepository repository = new UserRepository();

        public bool VerifyCurrentPassword(User currentUser, string password)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            // Read the current account from the database using its stable ID.
            User? user = repository.GetById(currentUser.UserId);

            if (user == null || !user.IsActive || user.Role != currentUser.Role)
            {
                return false;
            }

            return PasswordService.VerifyPassword(password, user.PasswordHash);
        }
    }
}
