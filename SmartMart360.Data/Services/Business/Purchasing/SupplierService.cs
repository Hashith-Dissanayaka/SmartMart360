using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories.Business.Purchasing;

namespace SmartMart360.Data.Services.Business.Purchasing
{
    public class SupplierService
    {
        private readonly SupplierRepository repository = new SupplierRepository();

        // UI visibility helper only. Every database operation checks permissions again.
        public bool CanManageSuppliers(User currentUser)
        {
            return currentUser != null && currentUser.IsActive && currentUser.UserId > 0
                && currentUser.Role == "Manager";
        }

        private void CheckAccess(User currentUser, bool write,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (currentUser == null || !currentUser.IsActive || currentUser.UserId <= 0)
                throw new InvalidOperationException("Sign in with an active account.");

            string query = "SELECT role, is_active FROM users WHERE user_id = @id";
            if (write)
                query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", currentUser.UserId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean("is_active") ||
                reader.GetString("role") != currentUser.Role)
                throw new InvalidOperationException("Your account has changed. Sign in again.");

            string role = reader.GetString("role");
            if (role != "Manager" && role != "Stock Keeper")
                throw new InvalidOperationException("You do not have access to suppliers.");
            if (write && role != "Manager")
                throw new InvalidOperationException("Only a Manager can modify suppliers.");
        }

        private void ValidateAndNormalize(Supplier supplier)
        {
            string error = SupplierValidationService.ValidateSupplier(supplier);
            if (error != "")
                throw new InvalidOperationException(error);
            SupplierValidationService.NormalizeSupplier(supplier);
        }

        private Supplier RequireSupplier(int supplierId, bool lockRow,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (supplierId <= 0)
                throw new InvalidOperationException("Select a valid supplier.");
            Supplier? supplier = repository.GetSupplier(supplierId, lockRow, con, transaction);
            if (supplier == null)
                throw new InvalidOperationException("Supplier not found. Refresh the list.");
            return supplier;
        }

        public List<Supplier> GetSuppliers(User currentUser, bool activeOnly = false)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<Supplier> suppliers = repository.GetSuppliers(activeOnly, con, transaction);
            transaction.Commit();
            return suppliers;
        }

        public Supplier GetSupplier(User currentUser, int supplierId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            Supplier supplier = RequireSupplier(supplierId, false, con, transaction);
            transaction.Commit();
            return supplier;
        }

        // Read-only preflight for the Add/Edit dialog. The write methods still recheck uniqueness.
        public bool SupplierNameExists(User currentUser, string name, int excludedId)
        {
            string error = SupplierValidationService.ValidateName(name);
            if (error != "") throw new InvalidOperationException(error);
            if (!CanManageSuppliers(currentUser) || excludedId < 0)
                throw new InvalidOperationException("Only a Manager can check supplier names for editing.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            bool exists = repository.NameExists(name.Trim(), excludedId, con, transaction);
            transaction.Commit();
            return exists;
        }

        public int AddSupplier(User currentUser, Supplier supplier)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                CheckAccess(currentUser, true, con, transaction);
                ValidateAndNormalize(supplier);
                if (supplier.SupplierId != 0 || !supplier.IsActive)
                    throw new InvalidOperationException("A new supplier must have no ID and be active.");
                if (repository.NameExists(supplier.SupplierName, 0, con, transaction))
                    throw new InvalidOperationException("A supplier with this name already exists. Check inactive suppliers too.");
                int supplierId = repository.AddSupplier(supplier, con, transaction);
                transaction.Commit();
                return supplierId;
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new InvalidOperationException("A supplier with this name already exists.", ex);
            }
            // Disposing an uncommitted transaction rolls back the write.
        }

        public void UpdateSupplier(User currentUser, Supplier supplier)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                CheckAccess(currentUser, true, con, transaction);
                ValidateAndNormalize(supplier);
                Supplier existing = RequireSupplier(supplier.SupplierId, true, con, transaction);
                if (existing.IsActive != supplier.IsActive)
                    throw new InvalidOperationException("Supplier status has changed. Refresh the supplier before editing.");
                if (repository.NameExists(supplier.SupplierName, supplier.SupplierId, con, transaction))
                    throw new InvalidOperationException("A supplier with this name already exists. Check inactive suppliers too.");
                repository.UpdateSupplier(supplier, con, transaction);
                transaction.Commit();
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new InvalidOperationException("A supplier with this name already exists.", ex);
            }
        }

        public void SetStatus(User currentUser, int supplierId, bool isActive)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            Supplier existing = RequireSupplier(supplierId, true, con, transaction);
            if (existing.IsActive != isActive)
                repository.SetStatus(supplierId, isActive, con, transaction);
            transaction.Commit();
        }
    }
}
