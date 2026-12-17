using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Services;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories;

namespace SmartMart360.Data.Services
{
    public class UserManagementService
    {
        private readonly UserRepository repository = new UserRepository();

        private void CheckAdmin(User currentUser, User? databaseUser)
        {
            if (!currentUser.IsActive || currentUser.Role != "Admin" ||
                databaseUser == null || !databaseUser.IsActive || databaseUser.Role != "Admin")
            {
                throw new InvalidOperationException("Administrator access is required. Sign in again.");
            }
        }

        private User GetAdmin(User currentUser, MySqlConnection con, MySqlTransaction transaction)
        {
            User? admin = repository.GetById(currentUser.UserId, con, transaction);
            CheckAdmin(currentUser, admin);
            if (admin == null)
            {
                throw new InvalidOperationException("Administrator account not found.");
            }
            return admin;
        }

        private void CheckPassword(User admin, string password)
        {
            if (!PasswordService.VerifyPassword(password, admin.PasswordHash))
            {
                throw new InvalidOperationException("Administrator password verification failed. Try again.");
            }
        }

        private User GetTarget(int userId, MySqlConnection con, MySqlTransaction transaction)
        {
            User? target = repository.GetById(userId, con, transaction);
            if (target == null)
            {
                throw new InvalidOperationException("User account not found. Refresh the list.");
            }
            return target;
        }

        private void CheckValidation(string error)
        {
            if (error != "")
            {
                throw new InvalidOperationException(error);
            }
        }

        public List<User> GetUsers(User currentUser)
        {
            CheckAdmin(currentUser, repository.GetById(currentUser.UserId));
            return repository.GetAllUsers();
        }

        public void AddUser(User currentUser, string fullName, string username, string role,
            string password, string confirmPassword, string adminPassword)
        {
            CheckValidation(UserValidationService.ValidateUserDetails(fullName, username, role));
            CheckValidation(UserValidationService.ValidatePassword(password, confirmPassword));
            fullName = fullName.Trim();
            username = username.Trim();

            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            repository.LockUsers(con, transaction);
            User admin = GetAdmin(currentUser, con, transaction);
            CheckPassword(admin, adminPassword);
            if (repository.UsernameExists(username, 0, con, transaction))
            {
                throw new InvalidOperationException("Username is already in use.");
            }

            User user = new User();
            user.FullName = fullName;
            user.Username = username;
            user.Role = role;
            user.PasswordHash = PasswordService.HashPassword(password);
            user.IsActive = true;
            repository.AddUser(user, con, transaction);
            transaction.Commit();
        }

        public void UpdateUser(User currentUser, int userId, string fullName, string username,
            string role, string adminPassword)
        {
            CheckValidation(UserValidationService.ValidateUserDetails(fullName, username, role));
            fullName = fullName.Trim();
            username = username.Trim();

            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            repository.LockUsers(con, transaction);
            User admin = GetAdmin(currentUser, con, transaction);
            User target = GetTarget(userId, con, transaction);

            if (target.UserId == currentUser.UserId && role != target.Role)
            {
                throw new InvalidOperationException("You cannot change your own role.");
            }
            if (target.Role == "Admin" && target.IsActive && role != "Admin" &&
                repository.CountActiveAdmins(con, transaction) <= 1)
            {
                throw new InvalidOperationException("The last active administrator cannot be demoted.");
            }
            // Re-check the actual stored username and role, not the UI snapshot.
            if (target.Username != username || target.Role != role)
            {
                CheckPassword(admin, adminPassword);
            }
            if (repository.UsernameExists(username, userId, con, transaction))
            {
                throw new InvalidOperationException("Username is already in use.");
            }

            target.FullName = fullName;
            target.Username = username;
            target.Role = role;
            repository.UpdateUser(target, con, transaction);
            transaction.Commit();
        }

        public void ResetPassword(User currentUser, int userId, string password,
            string confirmPassword, string adminPassword)
        {
            CheckValidation(UserValidationService.ValidatePassword(password, confirmPassword));

            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            repository.LockUsers(con, transaction);
            User admin = GetAdmin(currentUser, con, transaction);
            CheckPassword(admin, adminPassword);
            GetTarget(userId, con, transaction);
            string passwordHash = PasswordService.HashPassword(password);
            repository.UpdatePassword(userId, passwordHash, con, transaction);
            transaction.Commit();
        }

        public void ChangeStatus(User currentUser, int userId, bool activate, string adminPassword)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            repository.LockUsers(con, transaction);
            User admin = GetAdmin(currentUser, con, transaction);
            CheckPassword(admin, adminPassword);
            User target = GetTarget(userId, con, transaction);

            if (target.UserId == currentUser.UserId && !activate)
            {
                throw new InvalidOperationException("You cannot deactivate your own account.");
            }
            if (target.Role == "Admin" && target.IsActive && !activate &&
                repository.CountActiveAdmins(con, transaction) <= 1)
            {
                throw new InvalidOperationException("The last active administrator cannot be deactivated.");
            }
            repository.UpdateStatus(userId, activate, con, transaction);
            transaction.Commit();
        }
    }
}
