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
    public class BrandService
    {
        private readonly BrandRepository repository =
            new BrandRepository();

        private readonly UserRepository userRepository =
            new UserRepository();

        public bool CanManage(User currentUser)
        {
            return currentUser != null &&
                   currentUser.IsActive &&
                   currentUser.Role == "Manager" &&
                   PermissionService.CanAccess(
                       currentUser.Role, "Brands");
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
                user.Role, "Brands"))
            {
                throw new InvalidOperationException(
                    "You do not have permission to view brands.");
            }

            if (requireWrite && user.Role != "Manager")
            {
                throw new InvalidOperationException(
                    "Only managers can modify brands.");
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

        private string ValidateName(string? brandName)
        {
            string error =
                BrandValidationService.ValidateBrandName(
                    brandName);

            if (error != "")
            {
                throw new InvalidOperationException(error);
            }

            return BrandValidationService.NormalizeName(
                brandName);
        }

        private Brand GetTarget(
            int brandId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            Brand? brand = repository.GetByIdForUpdate(
                brandId, con, transaction);

            if (brand == null)
            {
                throw new InvalidOperationException(
                    "Brand not found. Refresh the list.");
            }

            return brand;
        }

        public List<Brand> GetAll(User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetAll();
        }

        public List<Brand> GetActiveBrands(
            User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetActiveBrands();
        }

        public Brand GetById(
            User currentUser, int brandId)
        {
            CheckReadAccess(currentUser);

            Brand? brand =
                repository.GetById(brandId);

            if (brand == null)
            {
                throw new InvalidOperationException(
                    "Brand not found. Refresh the list.");
            }

            return brand;
        }

        // Check the proposed name without saving anything.
        // An empty result means valid; database errors are allowed to reach the UI.
        // A zero exclusion means a new brand (not a database record).
        public string ValidateNameAvailability(
            User currentUser, string? brandName, int excludeBrandId = 0)
        {
            CheckPermission(currentUser, true);
            CheckReadAccess(currentUser);

            string error = BrandValidationService.ValidateBrandName(brandName);

            if (error != "")
            {
                return error;
            }

            string name = BrandValidationService.NormalizeName(brandName);

            if (repository.NameExists(name, excludeBrandId))
            {
                return "Brand name already exists.";
            }

            return "";
        }

        // Compare the values originally loaded by the dialog with the locked row.
        // Do not mutate the original snapshot in the dialog before saving.
        private void CheckUnchanged(Brand original, Brand current)
        {
            if (!string.Equals(original.BrandName, current.BrandName,
                    StringComparison.Ordinal) ||
                original.IsActive != current.IsActive ||
                original.CreatedAt != current.CreatedAt ||
                original.UpdatedAt != current.UpdatedAt)
            {
                throw new InvalidOperationException(
                    "This brand has changed. Refresh the list and try again.");
            }
        }

        public void Add(
            User currentUser, string? brandName)
        {
            CheckPermission(currentUser, true);

            string name = ValidateName(brandName);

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
                    "Brand name already exists.");
            }

            Brand brand = new Brand();

            brand.BrandName = name;
            brand.IsActive = true;

            repository.Add(brand, con, transaction);

            transaction.Commit();
        }

        public void UpdateName(
            User currentUser,
            Brand original,
            string? brandName)
        {
            CheckPermission(currentUser, true);

            if (original == null || original.BrandId <= 0)
            {
                throw new InvalidOperationException(
                    "Select a valid brand. Refresh the list.");
            }

            int brandId = original.BrandId;
            string name = ValidateName(brandName);

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            Brand current = GetTarget(brandId, con, transaction);
            CheckUnchanged(original, current);

            if (repository.NameExists(
                name, brandId, con, transaction))
            {
                throw new InvalidOperationException(
                    "Brand name already exists.");
            }

            if (!string.Equals(current.BrandName, name, StringComparison.Ordinal))
            {
                repository.UpdateName(
                    brandId, name, con, transaction);
            }

            transaction.Commit();
        }

        public void SetStatus(
            User currentUser,
            Brand original,
            bool isActive)
        {
            CheckPermission(currentUser, true);

            if (original == null || original.BrandId <= 0)
            {
                throw new InvalidOperationException(
                    "Select a valid brand. Refresh the list.");
            }

            int brandId = original.BrandId;

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            Brand brand = GetTarget(
                brandId, con, transaction);
            CheckUnchanged(original, brand);

            if (brand.IsActive != isActive)
            {
                repository.SetStatus(
                    brandId, isActive, con, transaction);
            }

            transaction.Commit();
        }
    }
}
