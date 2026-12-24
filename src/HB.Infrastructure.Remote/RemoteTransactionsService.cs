using HB.Application;
using HB.Domain;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteTransactionsService : RemoteClientBase, ITransactionsService
    {
        public RemoteTransactionsService(HttpClient http, HbTokenProvider tokens, string tablespace)
            : base(http, tokens, tablespace)
        {
        }

        public async Task<IReadOnlyList<Transaction>> GetTransactionsAsync()
        {
            return await GetAsync<List<Transaction>>("/api/transactions").ConfigureAwait(false);
        }

        public async Task<long> AddTransactionAsync(Transaction transaction)
        {
            return await PostAsync<long>("/api/transactions", transaction).ConfigureAwait(false);
        }

        public async Task UpdateTransactionAsync(Transaction transaction)
        {
            await PutAsync<long>("/api/transactions/" + transaction.Id, transaction).ConfigureAwait(false);
        }

        public async Task DeleteTransactionAsync(long id)
        {
            await DeleteAsync("/api/transactions/" + id).ConfigureAwait(false);
        }
    }
}
