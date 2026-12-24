using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class TransactionsRepository : Component, ITransactionsRepository
    {
        private readonly IHbDbConnection _connection;

        [HbServiceRequired]
        public TransactionsRepository(IHbDbConnection connection)
        {
            _connection = connection;
        }

        public async Task<long> AddAsync(Transaction transaction)
        {
            Transaction.Validate(transaction);
            var record = ToRecord(transaction);
            return await _connection.DataConnection.InsertWithInt64IdentityAsync(record).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Transaction>> GetAllAsync()
        {
            var records = await _connection.GetTable<TransactionRecord>().ToListAsync().ConfigureAwait(false);
            return records.Select(ToDomain).ToList();
        }

        public async Task UpdateAsync(Transaction transaction)
        {
            Transaction.Validate(transaction);
            var record = ToRecord(transaction);
            await _connection.DataConnection.UpdateAsync(record).ConfigureAwait(false);
        }

        public async Task DeleteAsync(long id)
        {
            await _connection.GetTable<TransactionRecord>()
                .Where(r => r.Id == id)
                .DeleteAsync()
                .ConfigureAwait(false);
        }

        private static TransactionRecord ToRecord(Transaction transaction)
        {
            return new TransactionRecord
            {
                Id = transaction.Id,
                Date = transaction.Date,
                DebitAccountId = transaction.DebitAccountId,
                CreditAccountId = transaction.CreditAccountId,
                Amount = transaction.Amount,
                Quantity = transaction.Quantity,
                Comment = transaction.Comment,
                OperationKind = (byte)transaction.OperationKind,
                CounterpartyName = transaction.CounterpartyName
            };
        }

        private static Transaction ToDomain(TransactionRecord record)
        {
            return new Transaction
            {
                Id = record.Id,
                Date = record.Date,
                DebitAccountId = record.DebitAccountId,
                CreditAccountId = record.CreditAccountId,
                Amount = record.Amount,
                Quantity = record.Quantity,
                Comment = record.Comment ?? string.Empty,
                OperationKind = (OperationKind)record.OperationKind,
                CounterpartyName = record.CounterpartyName
            };
        }
    }
}
