using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories
{
    public class UserRepository
    {
        private User ReadUser(MySqlDataReader reader, bool includePasswordHash)
        {
            User user = new User();
            user.UserId = reader.GetInt32("user_id");
            user.FullName = reader.GetString("full_name");
            user.Username = reader.GetString("username");
            user.Role = reader.GetString("role");
            user.IsActive = reader.GetBoolean("is_active");
            if (includePasswordHash)
            {
                user.PasswordHash = reader.GetString("password_hash");
            }
            if (!reader.IsDBNull(reader.GetOrdinal("created_at")))
            {
                user.CreatedAt = reader.GetDateTime("created_at");
            }
            if (!reader.IsDBNull(reader.GetOrdinal("updated_at")))
            {
                user.UpdatedAt = reader.GetDateTime("updated_at");
            }
            if (!reader.IsDBNull(reader.GetOrdinal("last_login")))
            {
                user.LastLogin = reader.GetDateTime("last_login");
            }
            return user;
        }

        // Existing login functionality.
        public User? GetByUsername(string username)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT * FROM users WHERE username = @username", con);
            cmd.Parameters.AddWithValue("@username", username);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                return ReadUser(reader, true);
            }
            return null;
        }

        public void UpdateLastLogin(int userId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlCommand cmd = new MySqlCommand(
                "UPDATE users SET last_login = NOW() WHERE user_id = @userId", con);
            cmd.Parameters.AddWithValue("@userId", userId);
            cmd.ExecuteNonQuery();
        }

        public List<User> GetAllUsers()
        {
            List<User> users = new List<User>();
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            string query = @"SELECT user_id, full_name, username, role, is_active,
                                    created_at, updated_at, last_login
                             FROM users ORDER BY user_id";
            using MySqlCommand cmd = new MySqlCommand(query, con);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                users.Add(ReadUser(reader, false));
            }
            return users;
        }

        // Used by the existing password verification service.
        public User? GetById(int userId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT * FROM users WHERE user_id = @userId", con);
            cmd.Parameters.AddWithValue("@userId", userId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                return ReadUser(reader, true);
            }
            return null;
        }

        // All account writes lock the same rows in one transaction.
        internal void LockUsers(MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT user_id FROM users ORDER BY user_id FOR UPDATE", con, transaction);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                // Read every row so the statement finishes before the next command.
            }
        }

        internal User? GetById(int userId, MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT * FROM users WHERE user_id = @userId", con, transaction);
            cmd.Parameters.AddWithValue("@userId", userId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                return ReadUser(reader, true);
            }
            return null;
        }

        internal bool UsernameExists(string username, int excludeUserId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"SELECT COUNT(*) FROM users
                             WHERE username = @username AND user_id <> @excludeUserId";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@username", username);
            cmd.Parameters.AddWithValue("@excludeUserId", excludeUserId);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }

        internal int CountActiveAdmins(MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "SELECT COUNT(*) FROM users WHERE role = 'Admin' AND is_active = TRUE", con, transaction);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        internal void AddUser(User user, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"INSERT INTO users (full_name, username, password_hash, role, is_active)
                             VALUES (@fullName, @username, @passwordHash, @role, TRUE)";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@fullName", user.FullName);
            cmd.Parameters.AddWithValue("@username", user.Username);
            cmd.Parameters.AddWithValue("@passwordHash", user.PasswordHash);
            cmd.Parameters.AddWithValue("@role", user.Role);
            ExecuteWrite(cmd);
        }

        internal void UpdateUser(User user, MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"UPDATE users SET full_name = @fullName, username = @username,
                             role = @role WHERE user_id = @userId";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@fullName", user.FullName);
            cmd.Parameters.AddWithValue("@username", user.Username);
            cmd.Parameters.AddWithValue("@role", user.Role);
            cmd.Parameters.AddWithValue("@userId", user.UserId);
            ExecuteWrite(cmd);
        }

        internal void UpdatePassword(int userId, string passwordHash,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "UPDATE users SET password_hash = @passwordHash WHERE user_id = @userId", con, transaction);
            cmd.Parameters.AddWithValue("@passwordHash", passwordHash);
            cmd.Parameters.AddWithValue("@userId", userId);
            ExecuteWrite(cmd);
        }

        internal void UpdateStatus(int userId, bool isActive,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "UPDATE users SET is_active = @isActive WHERE user_id = @userId", con, transaction);
            cmd.Parameters.AddWithValue("@isActive", isActive);
            cmd.Parameters.AddWithValue("@userId", userId);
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
                    throw new InvalidOperationException("Username is already in use.");
                }
                throw;
            }
        }
    }
}
