using System.Reflection;
using Microsoft.Data.SqlClient;

namespace HB.Infrastructure.Data.Migration
{
    public sealed class DbMigrator
    {
        private const string TenantScriptResource = "HB.Infrastructure.Data.db.tenant.template.sql";

        private readonly string _masterConnectionString;
        private readonly string _databaseName;
        private readonly string _dataFilePath;
        private readonly string _logFilePath;

        public DbMigrator(string masterConnectionString, string databaseName, string dataFilePath, string logFilePath)
        {
            _masterConnectionString = masterConnectionString;
            _databaseName = databaseName;
            _dataFilePath = dataFilePath;
            _logFilePath = logFilePath;
        }

        public void Migrate()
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

            ExecuteScript(LoadTenantScript());
        }

        private bool DatabaseExists()
        {
            using var connection = new SqlConnection(_masterConnectionString);
            connection.Open();

            using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
            command.Parameters.AddWithValue("@name", _databaseName);

            var result = command.ExecuteScalar();
            return result is not null && result != DBNull.Value;
        }

        private void CreateDatabase()
        {
            var sql = "CREATE DATABASE [" + _databaseName + "] " +
                      "ON PRIMARY (NAME = N'" + _databaseName + "', FILENAME = N'" + _dataFilePath + "') " +
                      "LOG ON (NAME = N'" + _databaseName + "_log', FILENAME = N'" + _logFilePath + "')";

            using var connection = new SqlConnection(_masterConnectionString);
            connection.Open();

            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void ExecuteScript(string script)
        {
            var builder = new SqlConnectionStringBuilder(_masterConnectionString)
            {
                InitialCatalog = _databaseName
            };

            using var connection = new SqlConnection(builder.ConnectionString);
            connection.Open();

            using var command = new SqlCommand(script, connection);
            command.ExecuteNonQuery();
        }

        private static string LoadTenantScript()
        {
            var assembly = typeof(DbMigrator).Assembly;
            using var stream = assembly.GetManifestResourceStream(TenantScriptResource)
                ?? throw new InvalidOperationException("Embedded resource db/tenant/template.sql not found.");

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
