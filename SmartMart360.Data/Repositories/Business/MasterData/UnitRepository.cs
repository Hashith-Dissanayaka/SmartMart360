using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories.Business.MasterData
{
    public class UnitRepository
    {
        private Unit ReadUnit(MySqlDataReader reader)
        {
            Unit unit = new Unit();

            unit.UnitId =
                reader.GetInt32("unit_id");

            unit.UnitName =
                reader.GetString("unit_name");

            unit.UnitSymbol = reader.GetString("unit_symbol");
            unit.AllowsDecimal = reader.GetBoolean("allows_decimal");

            unit.IsActive =
                reader.GetBoolean("is_active");

            unit.CreatedAt =
                reader.GetDateTime("created_at");

            unit.UpdatedAt =
                reader.GetDateTime("updated_at");

            return unit;
        }

        public List<Unit> GetAll()
        {
            List<Unit> units = new List<Unit>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT unit_id,
                                    unit_name, unit_symbol, allows_decimal,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM units
                             ORDER BY unit_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                units.Add(ReadUnit(reader));
            }

            return units;
        }

        public List<Unit> GetActiveUnits()
        {
            List<Unit> units = new List<Unit>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT unit_id,
                                    unit_name, unit_symbol, allows_decimal,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM units
                             WHERE is_active = TRUE
                             ORDER BY unit_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                units.Add(ReadUnit(reader));
            }

            return units;
        }

        public Unit? GetById(int unitId)
        {
            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT unit_id, unit_name, unit_symbol, allows_decimal, is_active,
                                    created_at, updated_at
                             FROM units
                             WHERE unit_id = @unitId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            cmd.Parameters.AddWithValue(
                "@unitId", unitId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadUnit(reader);
            }

            return null;
        }

        internal Unit? GetByIdForUpdate(
            int unitId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"SELECT unit_id, unit_name, unit_symbol, allows_decimal, is_active,
                                    created_at, updated_at
                             FROM units
                             WHERE unit_id = @unitId
                             FOR UPDATE";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@unitId", unitId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadUnit(reader);
            }

            return null;
        }

        // Both unique constraints include inactive units and use DB collation.
        internal string DuplicateError(string name, string symbol, int excludeUnitId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            return DuplicateError(name, symbol, excludeUnitId, con, null);
        }

        internal string DuplicateError(string name, string symbol, int excludeUnitId,
            MySqlConnection con, MySqlTransaction? transaction)
        {
            string query = @"SELECT EXISTS(SELECT 1 FROM units
                                WHERE unit_name = @name AND unit_id <> @id),
                                    EXISTS(SELECT 1 FROM units
                                WHERE unit_symbol = @symbol AND unit_id <> @id)";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@symbol", symbol);
            cmd.Parameters.AddWithValue("@id", excludeUnitId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                if (reader.GetBoolean(0)) return "Unit name already exists.";
                if (reader.GetBoolean(1)) return "Unit symbol already exists.";
            }
            return "";
        }

        // Called only after locking the target unit row. ProductService also
        // locks unit lookups before inserting/updating product references.
        internal bool IsReferenced(int unitId, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"SELECT EXISTS(SELECT 1 FROM products WHERE base_unit_id = @id)
                                OR EXISTS(SELECT 1 FROM product_purchase_units WHERE unit_id = @id)";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", unitId);
            return Convert.ToBoolean(cmd.ExecuteScalar());
        }

        internal void Add(Unit unit, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"INSERT INTO units (unit_name, unit_symbol, allows_decimal, is_active)
                             VALUES (@name, @symbol, @decimal, TRUE)";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@name", unit.UnitName);
            cmd.Parameters.AddWithValue("@symbol", unit.UnitSymbol);
            cmd.Parameters.AddWithValue("@decimal", unit.AllowsDecimal);
            ExecuteWrite(cmd);
        }

        internal void Update(int unitId, string name, string symbol, bool allowsDecimal,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE units SET unit_name = @name, unit_symbol = @symbol,
                             allows_decimal = @decimal WHERE unit_id = @id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@symbol", symbol);
            cmd.Parameters.AddWithValue("@decimal", allowsDecimal);
            cmd.Parameters.AddWithValue("@id", unitId);
            ExecuteWrite(cmd);
        }

        internal void SetStatus(
            int unitId,
            bool isActive,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"UPDATE units
                             SET is_active = @isActive
                             WHERE unit_id = @unitId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@isActive", isActive);

            cmd.Parameters.AddWithValue(
                "@unitId", unitId);

            ExecuteWrite(cmd);
        }

        private void ExecuteWrite(MySqlCommand cmd)
        {
            try
            {
                cmd.ExecuteNonQuery();
            }
            catch (MySqlException ex)
            {
                if (ex.Number == 1062)
                {
                    throw new InvalidOperationException(
                        "Unit name or symbol already exists. Use a unique name and symbol.");
                }

                throw;
            }
        }
    }
}
