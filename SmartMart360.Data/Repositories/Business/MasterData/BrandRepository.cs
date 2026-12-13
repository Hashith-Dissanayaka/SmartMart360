using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories.Business.MasterData
{
    public class BrandRepository
    {
        private Brand ReadBrand(MySqlDataReader reader)
        {
            Brand brand = new Brand();

            brand.BrandId =
                reader.GetInt32("brand_id");

            brand.BrandName =
                reader.GetString("brand_name");

            brand.IsActive =
                reader.GetBoolean("is_active");

            brand.CreatedAt =
                reader.GetDateTime("created_at");

            brand.UpdatedAt =
                reader.GetDateTime("updated_at");

            return brand;
        }

        public List<Brand> GetAll()
        {
            List<Brand> brands = new List<Brand>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT brand_id,
                                    brand_name,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM brands
                             ORDER BY brand_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                brands.Add(ReadBrand(reader));
            }

            return brands;
        }

        public List<Brand> GetActiveBrands()
        {
            List<Brand> brands = new List<Brand>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT brand_id,
                                    brand_name,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM brands
                             WHERE is_active = TRUE
                             ORDER BY brand_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                brands.Add(ReadBrand(reader));
            }

            return brands;
        }

        public Brand? GetById(int brandId)
        {
            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT brand_id, brand_name, is_active,
                                    created_at, updated_at
                             FROM brands
                             WHERE brand_id = @brandId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            cmd.Parameters.AddWithValue(
                "@brandId", brandId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadBrand(reader);
            }

            return null;
        }

        internal Brand? GetByIdForUpdate(
            int brandId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"SELECT brand_id, brand_name, is_active,
                                    created_at, updated_at
                             FROM brands
                             WHERE brand_id = @brandId
                             FOR UPDATE";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@brandId", brandId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadBrand(reader);
            }

            return null;
        }

        // Read-only lookup for live name validation through BrandService.
        internal bool NameExists(
            string brandName,
            int excludeBrandId)
        {
            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            return NameExists(brandName, excludeBrandId, con, null);
        }

        // The same check runs again within the write transaction before saving.
        internal bool NameExists(
            string brandName,
            int excludeBrandId,
            MySqlConnection con,
            MySqlTransaction? transaction)
        {
            string query = @"SELECT COUNT(*)
                             FROM brands
                             WHERE brand_name = @brandName
                             AND brand_id <> @excludeBrandId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@brandName", brandName);

            cmd.Parameters.AddWithValue(
                "@excludeBrandId", excludeBrandId);

            int count = Convert.ToInt32(cmd.ExecuteScalar());

            return count > 0;
        }

        internal void Add(
            Brand brand,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"INSERT INTO brands
                                (brand_name, is_active)
                             VALUES
                                (@brandName, @isActive)";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@brandName", brand.BrandName);

            cmd.Parameters.AddWithValue(
                "@isActive", brand.IsActive);

            ExecuteWrite(cmd);
        }

        internal void UpdateName(
            int brandId,
            string brandName,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"UPDATE brands
                             SET brand_name = @brandName
                             WHERE brand_id = @brandId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@brandName", brandName);

            cmd.Parameters.AddWithValue(
                "@brandId", brandId);

            ExecuteWrite(cmd);
        }

        internal void SetStatus(
            int brandId,
            bool isActive,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"UPDATE brands
                             SET is_active = @isActive
                             WHERE brand_id = @brandId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@isActive", isActive);

            cmd.Parameters.AddWithValue(
                "@brandId", brandId);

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
                        "Brand name already exists.");
                }

                throw;
            }
        }
    }
}
