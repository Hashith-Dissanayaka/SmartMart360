using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Data.Database;

namespace SmartMart360.Data.Repositories
{
    public class UserRepository
    {
        public User? GetByUsername(string username)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();

            con.Open();

            string query = "SELECT * FROM users WHERE username = @username";

            using MySqlCommand cmd = new MySqlCommand(query, con);

            cmd.Parameters.AddWithValue("@username", username);

            using MySqlDataReader reader = cmd.ExecuteReader();

            if (reader.Read())
            {
                User user = new User();

                user.UserId = reader.GetInt32("user_id");
                user.FullName = reader.GetString("full_name");
                user.Username = reader.GetString("username");
                user.PasswordHash = reader.GetString("password_hash");
                user.Role = reader.GetString("role");
                user.IsActive = reader.GetBoolean("is_active");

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

            return null;
        }

        public void UpdateLastLogin(int userId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();

            con.Open();

            string query = "UPDATE users SET last_login = NOW() WHERE user_id = @userId";

            using MySqlCommand cmd = new MySqlCommand(query, con);

            cmd.Parameters.AddWithValue("@userId", userId);

            cmd.ExecuteNonQuery();
        }
    }
}