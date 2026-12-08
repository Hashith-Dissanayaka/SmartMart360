using MySqlConnector;

namespace SmartMart360.Data.Database
{
    public class DatabaseConnection
    {
        public static MySqlConnection GetConnection()
        {
            MySqlConnection con = new MySqlConnection(
                "Server=localhost;Database=smartmart360_db;Uid=root;Pwd=Root;");

            return con;
        }
    }
}