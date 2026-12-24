using HB.Domain;

namespace HB.Application
{
    public interface ITransactionsService
    {
        Task<IReadOnlyList<Transaction>> GetTransactionsAsync();

        Task<long> AddTransactionAsync(Transaction transaction);

        Task UpdateTransactionAsync(Transaction transaction);

        Task DeleteTransactionAsync(long id);
    }
}
