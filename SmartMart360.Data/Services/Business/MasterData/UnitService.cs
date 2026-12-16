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
    public class UnitService
    {
        private readonly UnitRepository repository =
            new UnitRepository();

        private readonly UserRepository userRepository =
            new UserRepository();

        public bool CanManage(User currentUser)
        {
            return currentUser != null &&
                   currentUser.IsActive &&
                   currentUser.Role == "Manager" &&
                   PermissionService.CanAccess(
                       currentUser.Role, "Units");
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
                user.Role, "Units"))
            {
                throw new InvalidOperationException(
                    "You do not have permission to view units.");
            }

            if (requireWrite && user.Role != "Manager")
            {
                throw new InvalidOperationException(
                    "Only managers can modify units.");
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

        private void ValidateFields(string? name, string? symbol)
        {
            string error = UnitValidationService.ValidateUnit(name, symbol);
            if (error != "") throw new InvalidOperationException(error);
        }

        private Unit GetTarget(
            int unitId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            Unit? unit = repository.GetByIdForUpdate(
                unitId, con, transaction);

            if (unit == null)
            {
                throw new InvalidOperationException(
                    "Unit not found. Refresh the list.");
            }

            return unit;
        }

        public List<Unit> GetAll(User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetAll();
        }

        public List<Unit> GetActiveUnits(
            User currentUser)
        {
            CheckReadAccess(currentUser);

            return repository.GetActiveUnits();
        }

        public Unit GetById(
            User currentUser, int unitId)
        {
            CheckReadAccess(currentUser);

            Unit? unit =
                repository.GetById(unitId);

            if (unit == null)
            {
                throw new InvalidOperationException(
                    "Unit not found. Refresh the list.");
            }

            return unit;
        }

        // Live validation uses the same DB collation as the write checks.
        public string ValidateAvailability(User currentUser, string? name, string? symbol, int excludeUnitId = 0)
        {
            CheckPermission(currentUser, true);
            CheckReadAccess(currentUser);
            string error = UnitValidationService.ValidateUnit(name, symbol);
            if (error != "") return error;
            return repository.DuplicateError(UnitValidationService.NormalizeName(name),
                UnitValidationService.NormalizeSymbol(symbol), excludeUnitId);
        }

        // Compare the values originally loaded by the dialog with the locked row.
        // Do not mutate the original snapshot in the dialog before saving.
        private void CheckUnchanged(Unit original, Unit current)
        {
            if (!string.Equals(original.UnitName, current.UnitName,
                    StringComparison.Ordinal) ||
                !string.Equals(original.UnitSymbol, current.UnitSymbol, StringComparison.Ordinal) ||
                original.AllowsDecimal != current.AllowsDecimal ||
                original.IsActive != current.IsActive ||
                original.CreatedAt != current.CreatedAt ||
                original.UpdatedAt != current.UpdatedAt)
            {
                throw new InvalidOperationException(
                    "This unit has changed. Refresh the list and try again.");
            }
        }

        public void Add(User currentUser, string? unitName, string? unitSymbol, bool allowsDecimal)
        {
            CheckPermission(currentUser, true);
            ValidateFields(unitName, unitSymbol);
            string name = UnitValidationService.NormalizeName(unitName);
            string symbol = UnitValidationService.NormalizeSymbol(unitSymbol);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckWriteAccess(currentUser, con, transaction);
            string error = repository.DuplicateError(name, symbol, 0, con, transaction);
            if (error != "") throw new InvalidOperationException(error);
            Unit unit = new Unit();
            unit.UnitName = name;
            unit.UnitSymbol = symbol;
            unit.AllowsDecimal = allowsDecimal;
            repository.Add(unit, con, transaction);
            transaction.Commit();
        }

        public void Update(User currentUser, Unit original, string? unitName, string? unitSymbol, bool allowsDecimal)
        {
            CheckPermission(currentUser, true);
            if (original == null || original.UnitId <= 0)
                throw new InvalidOperationException("Select a valid unit. Refresh the list.");
            ValidateFields(unitName, unitSymbol);
            string name = UnitValidationService.NormalizeName(unitName);
            string symbol = UnitValidationService.NormalizeSymbol(unitSymbol);
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckWriteAccess(currentUser, con, transaction);
            Unit current = GetTarget(original.UnitId, con, transaction);
            CheckUnchanged(original, current);
            if (current.AllowsDecimal != allowsDecimal &&
                repository.IsReferenced(current.UnitId, con, transaction))
                throw new InvalidOperationException("Cannot change decimal quantities: this unit is referenced by a product or purchase unit.");
            string error = repository.DuplicateError(name, symbol, current.UnitId, con, transaction);
            if (error != "") throw new InvalidOperationException(error);
            if (!string.Equals(current.UnitName, name, StringComparison.Ordinal) ||
                !string.Equals(current.UnitSymbol, symbol, StringComparison.Ordinal) ||
                current.AllowsDecimal != allowsDecimal)
                repository.Update(current.UnitId, name, symbol, allowsDecimal, con, transaction);
            transaction.Commit();
        }

        public void SetStatus(
            User currentUser,
            Unit original,
            bool isActive)
        {
            CheckPermission(currentUser, true);

            if (original == null || original.UnitId <= 0)
            {
                throw new InvalidOperationException(
                    "Select a valid unit. Refresh the list.");
            }

            int unitId = original.UnitId;

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            using MySqlTransaction transaction =
                con.BeginTransaction(IsolationLevel.ReadCommitted);

            CheckWriteAccess(currentUser, con, transaction);

            Unit unit = GetTarget(
                unitId, con, transaction);
            CheckUnchanged(original, unit);

            if (unit.IsActive != isActive)
            {
                if (!isActive && repository.IsReferenced(unitId, con, transaction))
                    throw new InvalidOperationException("Cannot deactivate: this unit is referenced by a product or purchase unit.");
                repository.SetStatus(
                    unitId, isActive, con, transaction);
            }

            transaction.Commit();
        }
    }
}
