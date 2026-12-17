using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Data.Repositories.Business.Purchasing
{
    // Database operations are internal. UI code must use SupplierService.
    public class SupplierRepository
    {
        private const string SupplierColumns = @"supplier_id, supplier_name,
            contact_person, phone, email, address, tax_registration_number,
            default_credit_days, notes, is_active, created_at, updated_at";

        private string? ReadOptional(MySqlDataReader reader, string column)
        {
            int index = reader.GetOrdinal(column);
            if (reader.IsDBNull(index))
                return null;
            return reader.GetString(index);
        }

        private Supplier ReadSupplier(MySqlDataReader reader)
        {
            Supplier supplier = new Supplier();
            supplier.SupplierId = reader.GetInt32("supplier_id");
            supplier.SupplierName = reader.GetString("supplier_name");
            supplier.ContactPerson = ReadOptional(reader, "contact_person");
            supplier.Phone = ReadOptional(reader, "phone");
            supplier.Email = ReadOptional(reader, "email");
            supplier.Address = ReadOptional(reader, "address");
            supplier.TaxRegistrationNumber = ReadOptional(reader, "tax_registration_number");
            supplier.DefaultCreditDays = reader.GetInt32("default_credit_days");
            supplier.Notes = ReadOptional(reader, "notes");
            supplier.IsActive = reader.GetBoolean("is_active");
            supplier.CreatedAt = reader.GetDateTime("created_at");
            supplier.UpdatedAt = reader.GetDateTime("updated_at");
            return supplier;
        }

        internal List<Supplier> GetSuppliers(bool activeOnly,
            MySqlConnection con, MySqlTransaction transaction)
        {
            List<Supplier> suppliers = new List<Supplier>();
            string query = "SELECT " + SupplierColumns + " FROM suppliers";
            if (activeOnly)
                query += " WHERE is_active = TRUE";
            query += " ORDER BY supplier_name, supplier_id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
                suppliers.Add(ReadSupplier(reader));
            return suppliers;
        }

        internal Supplier? GetSupplier(int supplierId, bool lockRow,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = "SELECT " + SupplierColumns +
                " FROM suppliers WHERE supplier_id = @id";
            if (lockRow)
                query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", supplierId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read())
                return null;
            return ReadSupplier(reader);
        }

        internal bool NameExists(string name, int excludedId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"SELECT COUNT(*) FROM suppliers
                WHERE supplier_name = @name AND supplier_id <> @id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@id", excludedId);
            return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }

        private void AddDetailsParameters(MySqlCommand cmd, Supplier supplier)
        {
            cmd.Parameters.AddWithValue("@name", supplier.SupplierName);
            cmd.Parameters.AddWithValue("@contact", (object?)supplier.ContactPerson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@phone", (object?)supplier.Phone ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@email", (object?)supplier.Email ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@address", (object?)supplier.Address ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@tax", (object?)supplier.TaxRegistrationNumber ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@credit", supplier.DefaultCreditDays);
            cmd.Parameters.AddWithValue("@notes", (object?)supplier.Notes ?? DBNull.Value);
        }

        internal int AddSupplier(Supplier supplier, MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"INSERT INTO suppliers
                (supplier_name, contact_person, phone, email, address,
                 tax_registration_number, default_credit_days, notes, is_active)
                VALUES (@name, @contact, @phone, @email, @address,
                 @tax, @credit, @notes, TRUE)";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            AddDetailsParameters(cmd, supplier);
            cmd.ExecuteNonQuery();
            return checked((int)cmd.LastInsertedId);
        }

        internal void UpdateSupplier(Supplier supplier, MySqlConnection con,
            MySqlTransaction transaction)
        {
            // Status is deliberately excluded. Use SetStatus for status changes.
            string query = @"UPDATE suppliers SET supplier_name = @name,
                contact_person = @contact, phone = @phone, email = @email,
                address = @address, tax_registration_number = @tax,
                default_credit_days = @credit, notes = @notes
                WHERE supplier_id = @id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            AddDetailsParameters(cmd, supplier);
            cmd.Parameters.AddWithValue("@id", supplier.SupplierId);
            cmd.ExecuteNonQuery();
        }

        internal void SetStatus(int supplierId, bool isActive,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE suppliers SET is_active = @active
                WHERE supplier_id = @id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@active", isActive);
            cmd.Parameters.AddWithValue("@id", supplierId);
            cmd.ExecuteNonQuery();
        }
    }
}
