using HB.Application;
using LinqToDB.Data;

namespace HB.Infrastructure.Data
{
    public sealed class Linq2DbTransactionScope : ITransactionScope
    {
        private readonly DataConnectionTransaction _transaction;
        private bool _completed;

        public Linq2DbTransactionScope(DataConnectionTransaction transaction)
        {
            _transaction = transaction;
        }

        public void Commit()
        {
            _transaction.Commit();
            _completed = true;
        }

        public void Rollback()
        {
            _transaction.Rollback();
            _completed = true;
        }

        public void Dispose()
        {
            if (!_completed)
            {
                _transaction.Rollback();
            }

            _transaction.Dispose();
        }
    }
}
