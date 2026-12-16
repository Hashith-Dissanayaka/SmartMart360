using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.Finance;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories.Business.Finance
{
    public class ExpenseRepository
    {
        private const string Columns = @"expense_id, expense_number, category, amount, expense_date,
            description, payment_method, payment_reference, status, created_by, created_at, updated_at,
            last_edited_by, last_edited_at, last_edit_reason, void_reason, voided_by, voided_at, revision";

        private Expense ReadExpense(MySqlDataReader reader)
        {
            Expense item = new Expense();
            item.ExpenseId = reader.GetInt32("expense_id");
            item.ExpenseNumber = reader.GetString("expense_number");
            item.Category = reader.GetString("category");
            item.Amount = reader.GetDecimal("amount");
            item.ExpenseDate = reader.GetDateTime("expense_date");
            item.Description = reader.GetString("description");
            item.PaymentMethod = reader.GetString("payment_method");
            item.PaymentReference = ReadOptionalText(reader, "payment_reference");
            item.Status = reader.GetString("status");
            item.CreatedBy = reader.GetInt32("created_by");
            item.CreatedAt = reader.GetDateTime("created_at");
            item.UpdatedAt = reader.GetDateTime("updated_at");
            item.LastEditedBy = ReadOptionalInt(reader, "last_edited_by");
            item.LastEditedAt = ReadOptionalDate(reader, "last_edited_at");
            item.LastEditReason = ReadOptionalText(reader, "last_edit_reason");
            item.VoidReason = ReadOptionalText(reader, "void_reason");
            item.VoidedBy = ReadOptionalInt(reader, "voided_by");
            item.VoidedAt = ReadOptionalDate(reader, "voided_at");
            item.Revision = reader.GetInt32("revision");
            return item;
        }

        private string? ReadOptionalText(MySqlDataReader reader, string name)
        {
            int index = reader.GetOrdinal(name);
            if (reader.IsDBNull(index)) return null;
            return reader.GetString(index);
        }

        private int? ReadOptionalInt(MySqlDataReader reader, string name)
        {
            int index = reader.GetOrdinal(name);
            if (reader.IsDBNull(index)) return null;
            return reader.GetInt32(index);
        }

        private DateTime? ReadOptionalDate(MySqlDataReader reader, string name)
        {
            int index = reader.GetOrdinal(name);
            if (reader.IsDBNull(index)) return null;
            return reader.GetDateTime(index);
        }

        // Repository access is internal; UI calls the authorized service.
        internal List<Expense> GetAll(MySqlConnection con, MySqlTransaction transaction)
        {
            List<Expense> expenses = new List<Expense>();
            using MySqlCommand cmd = new MySqlCommand("SELECT " + Columns +
                " FROM expenses ORDER BY expense_date DESC, expense_id DESC", con, transaction);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) expenses.Add(ReadExpense(reader));
            return expenses;
        }

        internal Expense? GetById(int id, MySqlConnection con, MySqlTransaction transaction, bool forUpdate)
        {
            string sql = "SELECT " + Columns + " FROM expenses WHERE expense_id = @id";
            if (forUpdate) sql += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(sql, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read()) return ReadExpense(reader);
            return null;
        }

        private void AddFields(MySqlCommand cmd, Expense item)
        {
            cmd.Parameters.AddWithValue("@category", item.Category);
            cmd.Parameters.AddWithValue("@amount", item.Amount);
            cmd.Parameters.AddWithValue("@date", item.ExpenseDate.Date);
            cmd.Parameters.AddWithValue("@description", item.Description);
            cmd.Parameters.AddWithValue("@method", item.PaymentMethod);
            cmd.Parameters.AddWithValue("@reference", (object?)item.PaymentReference ?? DBNull.Value);
        }

        internal void Add(Expense item, int actorId, MySqlConnection con, MySqlTransaction transaction)
        {
            const string sql = @"INSERT INTO expenses
                (expense_number, category, amount, expense_date, description, payment_method, payment_reference, created_by)
                VALUES (@number, @category, @amount, @date, @description, @method, @reference, @actor)";
            using MySqlCommand cmd = new MySqlCommand(sql, con, transaction);
            AddFields(cmd, item);
            cmd.Parameters.AddWithValue("@number", item.ExpenseNumber);
            cmd.Parameters.AddWithValue("@actor", actorId);
            if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Expense was not created.");
        }

        internal void Update(int id, int revision, Expense item, string reason, int actorId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            const string sql = @"UPDATE expenses SET category = @category, amount = @amount,
                expense_date = @date, description = @description, payment_method = @method,
                payment_reference = @reference, last_edited_by = @actor, last_edited_at = CURRENT_TIMESTAMP,
                last_edit_reason = @reason, updated_at = CURRENT_TIMESTAMP, revision = revision + 1
                WHERE expense_id = @id AND revision = @revision AND status = 'Active'";
            using MySqlCommand cmd = new MySqlCommand(sql, con, transaction);
            AddFields(cmd, item);
            AddAuditParameters(cmd, id, revision, reason, actorId);
            CheckMutation(cmd);
        }

        internal void Void(int id, int revision, string reason, int actorId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            const string sql = @"UPDATE expenses SET status = 'Voided', void_reason = @reason,
                voided_by = @actor, voided_at = CURRENT_TIMESTAMP, updated_at = CURRENT_TIMESTAMP,
                revision = revision + 1
                WHERE expense_id = @id AND revision = @revision AND status = 'Active'";
            using MySqlCommand cmd = new MySqlCommand(sql, con, transaction);
            AddAuditParameters(cmd, id, revision, reason, actorId);
            CheckMutation(cmd);
        }

        private void AddAuditParameters(MySqlCommand cmd, int id, int revision, string reason, int actorId)
        {
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@revision", revision);
            cmd.Parameters.AddWithValue("@reason", reason);
            cmd.Parameters.AddWithValue("@actor", actorId);
        }

        private void CheckMutation(MySqlCommand cmd)
        {
            if (cmd.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("Expense has changed or is voided. Refresh and try again.");
        }
    }
}
