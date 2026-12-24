using System.ComponentModel;
using HB.Abstracts;
using HB.Application;

namespace HB.Infrastructure.Data
{
    public sealed class Linq2DbUnitOfWork : Component, IUnitOfWork
    {
        private readonly IHbDbConnection _connection;

        [HbServiceRequired]
        public Linq2DbUnitOfWork(IHbDbConnection connection)
        {
            _connection = connection;
        }

        public ITransactionScope Begin()
        {
            return new Linq2DbTransactionScope(_connection.DataConnection.BeginTransaction());
        }
    }
}
