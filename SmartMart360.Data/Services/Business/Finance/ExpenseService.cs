using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Finance;
using SmartMart360.Core.Services;
using SmartMart360.Core.Services.Business.Finance;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories;
using SmartMart360.Data.Repositories.Business.Finance;

namespace SmartMart360.Data.Services.Business.Finance
{
    public class ExpenseService
    {
        private readonly ExpenseRepository repository = new ExpenseRepository();
        private readonly UserRepository userRepository = new UserRepository();

        private void CheckPermission(User? user)
        {
            if (user == null || user.UserId <= 0 || !user.IsActive)
                throw new InvalidOperationException("Access denied. Please sign in again.");
            if (user.Role != "Manager" || !PermissionService.CanAccess(user.Role, "Expenses"))
                throw new InvalidOperationException("Only managers can access expenses.");
        }

        // Use the same account locking order as existing UserRepository writes.
        // The account is re-read inside the transaction before accessing expenses.
        private void CheckAccess(User currentUser, MySqlConnection con, MySqlTransaction transaction)
        {
            CheckPermission(currentUser);
            userRepository.LockUsers(con, transaction);
            User? databaseUser = userRepository.GetById(currentUser.UserId, con, transaction);
            CheckPermission(databaseUser);
        }

        public List<Expense> GetAll(User currentUser)
        {
            CheckPermission(currentUser);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, con, transaction);
            List<Expense> result = repository.GetAll(con, transaction);
            transaction.Commit();
            return result;
        }

        public Expense GetById(User currentUser, int expenseId)
        {
            CheckPermission(currentUser);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, con, transaction);
            Expense? item = repository.GetById(expenseId, con, transaction, false);
            if (item == null) throw new InvalidOperationException("Expense not found. Refresh the list.");
            transaction.Commit();
            return item;
        }

        private Expense BuildExpense(string? category, decimal amount, DateTime? expenseDate,
            string? description, string? method, string? reference)
        {
            string error = ExpenseRules.ValidateExpense(category, amount, expenseDate, description,
                method, reference, DateTime.Today);
            if (error != "") throw new InvalidOperationException(error);
            Expense item = new Expense();
            item.Category = category!;
            item.Amount = amount;
            item.ExpenseDate = expenseDate!.Value.Date;
            item.Description = ExpenseRules.Normalize(description);
            item.PaymentMethod = method!;
            string normalizedReference = ExpenseRules.Normalize(reference);
            if (normalizedReference != "") item.PaymentReference = normalizedReference;
            return item;
        }

        private string CheckReason(string? reason)
        {
            string error = ExpenseRules.ValidateReason(reason);
            if (error != "") throw new InvalidOperationException(error);
            return ExpenseRules.Normalize(reason);
        }

        private void CheckOriginal(Expense? original)
        {
            if (original == null || original.ExpenseId <= 0 || original.Revision < 1)
                throw new InvalidOperationException("Select a valid expense. Refresh the list.");
        }

        private void CheckCurrent(Expense original, MySqlConnection con, MySqlTransaction transaction)
        {
            Expense? current = repository.GetById(original.ExpenseId, con, transaction, true);
            if (current == null) throw new InvalidOperationException("Expense not found. Refresh the list.");
            if (!current.IsActive) throw new InvalidOperationException("Voided expenses cannot be changed.");
            if (current.Revision != original.Revision)
                throw new InvalidOperationException("Expense has changed. Close this dialog and refresh the list.");
        }

        public void Add(User currentUser, string? category, decimal amount, DateTime? expenseDate,
            string? description, string? method, string? reference)
        {
            CheckPermission(currentUser);
            Expense item = BuildExpense(category, amount, expenseDate, description, method, reference);
            // 30 characters; no dependency on a shared sequence or hardcoded IDs.
            item.ExpenseNumber = "EXP-" + Guid.NewGuid().ToString("N").Substring(0, 26).ToUpperInvariant();
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, con, transaction);
            try
            {
                repository.Add(item, currentUser.UserId, con, transaction);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new InvalidOperationException("Expense number already exists. Please try saving again.");
            }
            transaction.Commit();
        }

        public void Update(User currentUser, Expense original, string? category, decimal amount,
            DateTime? expenseDate, string? description, string? method, string? reference, string? reason)
        {
            CheckPermission(currentUser);
            CheckOriginal(original);
            Expense item = BuildExpense(category, amount, expenseDate, description, method, reference);
            string editReason = CheckReason(reason);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, con, transaction);
            CheckCurrent(original, con, transaction);
            repository.Update(original.ExpenseId, original.Revision, item, editReason,
                currentUser.UserId, con, transaction);
            transaction.Commit();
        }

        public void Void(User currentUser, Expense original, string? reason)
        {
            CheckPermission(currentUser);
            CheckOriginal(original);
            string voidReason = CheckReason(reason);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, con, transaction);
            CheckCurrent(original, con, transaction);
            repository.Void(original.ExpenseId, original.Revision, voidReason, currentUser.UserId, con, transaction);
            transaction.Commit();
        }
    }
}
