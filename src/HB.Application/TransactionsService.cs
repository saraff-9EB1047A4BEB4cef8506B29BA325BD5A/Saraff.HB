using System.ComponentModel;
using HB.Abstracts;
using HB.Domain;

namespace HB.Application
{
    [HbProxyRequired]
    public sealed class TransactionsService : Component, ITransactionsService
    {
        private readonly ITransactionsRepository _transactions;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IHbDataChangeNotifier _notifier;

        [HbServiceRequired]
        public TransactionsService(ITransactionsRepository transactions, IPermissionService permissions, IUnitOfWork unitOfWork, IHbDataChangeNotifier notifier)
        {
            _transactions = transactions;
            _unitOfWork = unitOfWork;
            _notifier = notifier;
        }

        public Task<IReadOnlyList<Transaction>> GetTransactionsAsync()
        {
            return _transactions.GetAllAsync();
        }

        public async Task<long> AddTransactionAsync(Transaction transaction)
        {
            Transaction.Validate(transaction);

            using var scope = _unitOfWork.Begin();
            try
            {
                var id = await _transactions.AddAsync(transaction).ConfigureAwait(false);
                scope.Commit();
                _notifier.Notify(HbDataChangeKind.Transactions);
                return id;
            }
            catch
            {
                scope.Rollback();
                throw;
            }
        }

        public async Task UpdateTransactionAsync(Transaction transaction)
        {
            Transaction.Validate(transaction);

            using var scope = _unitOfWork.Begin();
            try
            {
                await _transactions.UpdateAsync(transaction).ConfigureAwait(false);
                scope.Commit();
                _notifier.Notify(HbDataChangeKind.Transactions);
            }
            catch
            {
                scope.Rollback();
                throw;
            }
        }

        public async Task DeleteTransactionAsync(long id)
        {
            using var scope = _unitOfWork.Begin();
            try
            {
                await _transactions.DeleteAsync(id).ConfigureAwait(false);
                scope.Commit();
                _notifier.Notify(HbDataChangeKind.Transactions);
            }
            catch
            {
                scope.Rollback();
                throw;
            }
        }
    }
}
