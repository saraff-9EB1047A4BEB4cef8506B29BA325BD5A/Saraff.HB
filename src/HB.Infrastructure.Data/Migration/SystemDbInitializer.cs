using System.Reflection;
using HB.Application;
using Microsoft.Data.SqlClient;

namespace HB.Infrastructure.Data.Migration
{
    public sealed class SystemDbInitializer
    {
        private const string SystemScriptResource = "HB.Infrastructure.Data.db.system.HB_System.sql";

        private readonly string _masterConnectionString;
        private readonly string _systemDatabaseName;
        private readonly string _dataFilePath;
        private readonly string _logFilePath;

        public SystemDbInitializer(string masterConnectionString, string systemDatabaseName, string dataFilePath, string logFilePath)
        {
            _masterConnectionString = masterConnectionString;
            _systemDatabaseName = systemDatabaseName;
            _dataFilePath = dataFilePath;
            _logFilePath = logFilePath;
        }

        public void Initialize()
        {
            var directory = Path.GetDirectoryName(_dataFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!DatabaseExists())
            {
                CreateDatabase();
            }

            ExecuteScript(LoadSystemScript());
        }

        public void SeedAdmin(string userName, string password)
        {
            string hash = new Pbkdf2PasswordHasher().Hash(password);

            Execute("IF NOT EXISTS (SELECT 1 FROM dbo.Subjects WHERE Name = @root) INSERT INTO dbo.Subjects (Name, Type) VALUES (@root, 1);",
                p => p.AddWithValue("@root", "root"));

            Execute("IF NOT EXISTS (SELECT 1 FROM dbo.Subjects WHERE Name = @name) INSERT INTO dbo.Subjects (Name, Type, PasswordHash) VALUES (@name, 0, @hash);",
                p =>
                {
                    p.AddWithValue("@name", userName);
                    p.AddWithValue("@hash", hash);
                });

            Execute(
                "IF NOT EXISTS (SELECT 1 FROM dbo.GroupMemberships gm " +
                "JOIN dbo.Subjects g ON g.Id = gm.GroupId " +
                "JOIN dbo.Subjects m ON m.Id = gm.SubjectId " +
                "WHERE g.Name = @root AND m.Name = @name) " +
                "INSERT INTO dbo.GroupMemberships (GroupId, SubjectId) " +
                "SELECT g.Id, m.Id FROM dbo.Subjects g, dbo.Subjects m WHERE g.Name = @root AND m.Name = @name;",
                p =>
                {
                    p.AddWithValue("@root", "root");
                    p.AddWithValue("@name", userName);
                });
        }

        public void SeedTablespace(string name, string connectionString)
        {
            Execute("IF NOT EXISTS (SELECT 1 FROM dbo.Tablespaces WHERE Name = @name) INSERT INTO dbo.Tablespaces (Name, ConnectionString) VALUES (@name, @cs);",
                p =>
                {
                    p.AddWithValue("@name", name);
                    p.AddWithValue("@cs", connectionString);
                });
        }

        private void Execute(string sql, Action<SqlParameterCollection>? configure = null)
        {
            var builder = new SqlConnectionStringBuilder(_masterConnectionString)
            {
                InitialCatalog = _systemDatabaseName
            };

            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();

            using var command = new SqlCommand(sql, connection);
            configure?.Invoke(command.Parameters);
            command.ExecuteNonQuery();
        }

        private bool DatabaseExists()
        {
            using var connection = new SqlConnection(_masterConnectionString);
            connection.Open();

            using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
            command.Parameters.AddWithValue("@name", _systemDatabaseName);

            var result = command.ExecuteScalar();
            return result is not null && result != DBNull.Value;
        }

        private void CreateDatabase()
        {
            var sql = "CREATE DATABASE [" + _systemDatabaseName + "] " +
                      "ON PRIMARY (NAME = N'" + _systemDatabaseName + "', FILENAME = N'" + _dataFilePath + "') " +
                      "LOG ON (NAME = N'" + _systemDatabaseName + "_log', FILENAME = N'" + _logFilePath + "')";

            using var connection = new SqlConnection(_masterConnectionString);
            connection.Open();

            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void ExecuteScript(string script)
        {
            var builder = new SqlConnectionStringBuilder(_masterConnectionString)
            {
                InitialCatalog = _systemDatabaseName
            };

            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();

            using var command = new SqlCommand(script, connection);
            command.ExecuteNonQuery();
        }

        private static string LoadSystemScript()
        {
            var assembly = typeof(SystemDbInitializer).Assembly;
            using var stream = assembly.GetManifestResourceStream(SystemScriptResource)
                ?? throw new InvalidOperationException("Embedded resource db/system/HB_System.sql not found.");

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
