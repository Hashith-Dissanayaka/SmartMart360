using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.MasterData;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories.Business.MasterData
{
    public class CategoryRepository
    {
        private Category ReadCategory(MySqlDataReader reader)
        {
            Category category = new Category();

            category.CategoryId =
                reader.GetInt32("category_id");

            category.CategoryName =
                reader.GetString("category_name");

            category.IsActive =
                reader.GetBoolean("is_active");

            category.CreatedAt =
                reader.GetDateTime("created_at");

            category.UpdatedAt =
                reader.GetDateTime("updated_at");

            return category;
        }

        public List<Category> GetAll()
        {
            List<Category> categories = new List<Category>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT category_id,
                                    category_name,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM categories
                             ORDER BY category_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                categories.Add(ReadCategory(reader));
            }

            return categories;
        }

        public List<Category> GetActiveCategories()
        {
            List<Category> categories = new List<Category>();

            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT category_id,
                                    category_name,
                                    is_active,
                                    created_at,
                                    updated_at
                             FROM categories
                             WHERE is_active = TRUE
                             ORDER BY category_name";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            using MySqlDataReader reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                categories.Add(ReadCategory(reader));
            }

            return categories;
        }

        public Category? GetById(int categoryId)
        {
            using MySqlConnection con =
                DatabaseConnection.GetConnection();

            con.Open();

            string query = @"SELECT *
                             FROM categories
                             WHERE category_id = @categoryId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con);

            cmd.Parameters.AddWithValue(
                "@categoryId", categoryId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadCategory(reader);
            }

            return null;
        }

        internal Category? GetByIdForUpdate(
            int categoryId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"SELECT *
                             FROM categories
                             WHERE category_id = @categoryId
                             FOR UPDATE";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@categoryId", categoryId);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                return ReadCategory(reader);
            }

            return null;
        }

        internal bool NameExists(
            string categoryName,
            int excludeCategoryId,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"SELECT COUNT(*)
                             FROM categories
                             WHERE category_name = @categoryName
                             AND category_id <> @excludeCategoryId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@categoryName", categoryName);

            cmd.Parameters.AddWithValue(
                "@excludeCategoryId", excludeCategoryId);

            int count = Convert.ToInt32(cmd.ExecuteScalar());

            return count > 0;
        }

        internal void Add(
            Category category,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"INSERT INTO categories
                                (category_name, is_active)
                             VALUES
                                (@categoryName, @isActive)";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@categoryName", category.CategoryName);

            cmd.Parameters.AddWithValue(
                "@isActive", category.IsActive);

            ExecuteWrite(cmd);
        }

        internal void UpdateName(
            int categoryId,
            string categoryName,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"UPDATE categories
                             SET category_name = @categoryName
                             WHERE category_id = @categoryId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@categoryName", categoryName);

            cmd.Parameters.AddWithValue(
                "@categoryId", categoryId);

            ExecuteWrite(cmd);
        }

        internal void SetStatus(
            int categoryId,
            bool isActive,
            MySqlConnection con,
            MySqlTransaction transaction)
        {
            string query = @"UPDATE categories
                             SET is_active = @isActive
                             WHERE category_id = @categoryId";

            using MySqlCommand cmd =
                new MySqlCommand(query, con, transaction);

            cmd.Parameters.AddWithValue(
                "@isActive", isActive);

            cmd.Parameters.AddWithValue(
                "@categoryId", categoryId);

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
                        "Category name already exists.");
                }

                throw;
            }
        }
    }
}