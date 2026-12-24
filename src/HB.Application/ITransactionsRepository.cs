using HB.Domain;

namespace HB.Application
{
    public interface ITransactionsRepository
    {
        Task<long> AddAsync(Transaction transaction);

        Task<IReadOnlyList<Transaction>> GetAllAsync();

        Task UpdateAsync(Transaction transaction);

        Task DeleteAsync(long id);
    }
}
