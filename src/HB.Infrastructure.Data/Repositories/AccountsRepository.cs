using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;
using Microsoft.Data.SqlClient;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class AccountsRepository : Component, IAccountsRepository
    {
        private readonly IHbDbConnection _connection;

        [HbServiceRequired]
        public AccountsRepository(IHbDbConnection connection)
        {
            _connection = connection;
        }

        public async Task<IReadOnlyList<Account>> GetAllAsync()
        {
            var records = await _connection.GetTable<AccountRecord>().ToListAsync().ConfigureAwait(false);
            return records.Select(ToDomain).ToList();
        }

        public async Task<int> AddAsync(Account account)
        {
            Account.Validate(account);
            var record = ToRecord(account);
            try
            {
                return await _connection.DataConnection.InsertWithInt32IdentityAsync(record).ConfigureAwait(false);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                if (await GetByCodeAsync(account.Code).ConfigureAwait(false) is not null)
                {
                    throw new AccountCodeConflictException(account.Code);
                }

                throw;
            }
        }

        public async Task<Account?> GetByIdAsync(int id)
        {
            var record = (await _connection.GetTable<AccountRecord>()
                .Where(r => r.Id == id)
                .ToListAsync()
                .ConfigureAwait(false)).FirstOrDefault();

            return record is null ? null : ToDomain(record);
        }

        public async Task<Account?> GetByCodeAsync(string code)
        {
            var record = (await _connection.GetTable<AccountRecord>()
                .Where(r => r.Code == code)
                .ToListAsync()
                .ConfigureAwait(false)).FirstOrDefault();

            return record is null ? null : ToDomain(record);
        }

        public async Task UpdateAsync(Account account)
        {
            Account.Validate(account);
            var record = ToRecord(account);
            await _connection.DataConnection.UpdateAsync(record).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id)
        {
            await _connection.GetTable<AccountRecord>()
                .Where(r => r.Id == id)
                .DeleteAsync()
                .ConfigureAwait(false);
        }

        public async Task<bool> IsReferencedAsync(int id)
        {
            return (await GetUsageAsync(id).ConfigureAwait(false)).IsReferenced;
        }

        public async Task<AccountUsage> GetUsageAsync(int id)
        {
            var debit = await _connection.GetTable<TransactionRecord>()
                .CountAsync(r => r.DebitAccountId == id)
                .ConfigureAwait(false);
            var credit = await _connection.GetTable<TransactionRecord>()
                .CountAsync(r => r.CreditAccountId == id)
                .ConfigureAwait(false);
            var profits = await _connection.GetTable<DepositProfitRecord>()
                .CountAsync(r => r.DepositAccountId == id || r.CurrencyAccountId == id)
                .ConfigureAwait(false);
            return new AccountUsage(debit, credit, profits);
        }

        public async Task<bool> HasTransactionPairAsync(int debitAccountId, int creditAccountId)
        {
            return await _connection.GetTable<TransactionRecord>()
                .AnyAsync(r => r.DebitAccountId == debitAccountId && r.CreditAccountId == creditAccountId)
                .ConfigureAwait(false);
        }

        public async Task<int> MergeExpenseArticleAsync(int sourceId, int destinationId)
        {
            using var transaction = _connection.DataConnection.BeginTransaction();
            try
            {
                var updated = await _connection.GetTable<TransactionRecord>()
                    .Where(r => r.CreditAccountId == sourceId)
                    .Set(r => r.CreditAccountId, destinationId)
                    .UpdateAsync()
                    .ConfigureAwait(false);
                await _connection.GetTable<AccountRecord>()
                    .Where(r => r.Id == sourceId)
                    .DeleteAsync()
                    .ConfigureAwait(false);
                transaction.Commit();
                return updated;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        private static AccountRecord ToRecord(Account account)
        {
            return new AccountRecord
            {
                Id = account.Id,
                Code = account.Code,
                Name = account.Name,
                Description = account.Description,
                Kind = (byte)account.Kind,
                ParentAccountId = account.ParentAccountId,
                Domain = (byte)account.Domain,
                CurrencyCode = account.CurrencyCode
            };
        }

        private static Account ToDomain(AccountRecord record)
        {
            return new Account
            {
                Id = record.Id,
                Code = record.Code,
                Name = record.Name,
                Description = record.Description ?? string.Empty,
                Kind = (AccountKind)record.Kind,
                ParentAccountId = record.ParentAccountId,
                Domain = (AccountDomain)record.Domain,
                CurrencyCode = record.CurrencyCode
            };
        }
    }
}
