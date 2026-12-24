using System.ComponentModel;
using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SqlServer;

namespace HB.Infrastructure.Data
{
    public sealed class HbDbConnection : Component, IHbDbConnection
    {
        private readonly DataConnection _connection;

        public HbDbConnection(string connectionString)
        {
            var provider = SqlServerTools.GetDataProvider(SqlServerVersion.v2025, SqlServerProvider.MicrosoftDataSqlClient);
            _connection = new DataConnection(new DataOptions().UseConnectionString(provider, connectionString));
        }

        public DataConnection DataConnection => _connection;

        public ITable<T> GetTable<T>()
            where T : class
        {
            return _connection.GetTable<T>();
        }

        public void CreateTable<T>()
            where T : class
        {
            _connection.CreateTable<T>();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _connection.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
