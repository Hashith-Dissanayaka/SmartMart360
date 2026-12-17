using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Core.Services;
using SmartMart360.Core.Services.Business.MasterData;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories;
using SmartMart360.Data.Repositories.Business.MasterData;

namespace SmartMart360.Data.Services.Business.MasterData
{
    public class CategoryService
    {
        private readonly CategoryRepository repository =
            new CategoryRepository();

        private readonly UserRepository userRepository =
            new UserRepository();

        public bool CanManage(User currentUser)
        {
            return currentUser != null &&
                   currentUser.IsActive &&
                   currentUser.Role == "Manager" &&
                   PermissionService.CanAccess(
                       currentUser.Role, "Categories");
        }

        private void CheckPermission(
            User? user, bool requireWrite)
        {
            if (user == null || !user.IsActive)
            {
                throw new InvalidOperationException(
                    "Access denied. Please sign in again.");
            }

            if (!PermissionService.CanAccess(
                user.Role, "Categories"))
            {
                throw new InvalidOperationException(
                    "You do not have permission to view categories.");
            }

            if (requireWrite && user.Role != "Manager")
            {
                throw new InvalidOperationException(
                    "Only managers can modify categories.");
            }
        }

        private void CheckAccess(
            User currentUser,
            User? databaseUser,
            bool requireWrite)
        {
            CheckPermission(currentUser, requireWrite);
            CheckPermission(databaseUser, requireWrite);

            if (databaseUser == null ||
                currentUser.Role != databaseUser.Role)
            {
                throw new InvalidOperationException(
                    "Your permissions have changed. Please sign in again.");
            }
        }

        private void CheckReadAccess(User currentUser)
        {
            CheckPermission(currentUser, false);

            User? databaseUser =
                userRepository.GetById(currentUser.UserId);

            CheckAccess(currentUser, databaseUser, false);
        }

        private void CheckWriteAccess(
            User currentUser,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            CheckPermission(currentUser, true);

            userRepository.LockUsers(con, transaction);

            User? databaseUser = userRepository.GetById(
                currentUser.UserId, con, transaction);

            CheckAccess(currentUser, databaseUser, true);
        }

        private string ValidateName(string? categoryName)
        {
            string error =
                CategoryValidationService.ValidateCategoryName(
                    categoryName);

            if (error != "")
            {
                throw new InvalidOperationException(error);
            }

            return CategoryValidationService.NormalizeName(
                categoryName);
        }

        private Category GetTarget(
            int categoryId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            Category? category = repository.GetByIdForUpdate(
                categoryId, con, transaction);

            if (category == null)
            {
                throw new InvalidOperationException(
                    "Category not found. Refresh the list.");
            }

            return category;
        }

        public List<Category> GetAll(User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetAll();
        }

        public List<Category> GetActiveCategories(
            User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetActiveCategories();
        }

        public Category GetById(
            User currentUser, int categoryId)
        {
            CheckReadAccess(currentUser);

            Category? category =
                repository.GetById(categoryId);

            if (category == null)
            {
                throw new InvalidOperationException(
                    "Category not found. Refresh the list.");
            }

            return category;
        }

        public void Add(
            User currentUser, string? categoryName)
        {
            CheckPermission(currentUser, true);

            string name = ValidateName(categoryName);

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            if (repository.NameExists(
                name, 0, con, transaction))
            {
                throw new InvalidOperationException(
                    "Category name already exists.");
            }

            Category category = new Category();

            category.CategoryName = name;
            category.IsActive = true;

            repository.Add(category, con, transaction);

            transaction.Commit();
        }

        public void UpdateName(
            User currentUser,
            int categoryId,
            string? categoryName)
        {
            CheckPermission(currentUser, true);

            string name = ValidateName(categoryName);

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            GetTarget(categoryId, con, transaction);

            if (repository.NameExists(
                name, categoryId, con, transaction))
            {
                throw new InvalidOperationException(
                    "Category name already exists.");
            }

            repository.UpdateName(
                categoryId, name, con, transaction);

            transaction.Commit();
        }

        public void SetStatus(
            User currentUser,
            int categoryId,
            bool isActive)
        {
            CheckPermission(currentUser, true);

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            Category category = GetTarget(
                categoryId, con, transaction);

            if (category.IsActive != isActive)
            {
                repository.SetStatus(
                    categoryId, isActive, con, transaction);
            }

            transaction.Commit();
        }
    }
}