using System.ComponentModel;
using HB.Application;

namespace HB.Bootstrap
{
    public sealed class HbSystemConnectionStringProvider : Component, IHbSystemConnectionStringProvider
    {
        private readonly string _connectionString;

        public HbSystemConnectionStringProvider(string connectionString)
        {
            _connectionString = connectionString;
        }

        public string GetSystemConnectionString()
        {
            return _connectionString;
        }
    }
}
