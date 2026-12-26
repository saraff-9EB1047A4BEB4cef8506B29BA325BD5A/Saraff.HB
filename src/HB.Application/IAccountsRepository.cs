using HB.Domain;

namespace HB.Application
{
    public sealed class AccountCodeConflictException : Exception
    {
        public AccountCodeConflictException(string code)
            : base($"Account code '{code}' is already in use.")
        {
            Code = code;
        }

        public string Code { get; }
    }

    public sealed record AccountUsage(int DebitTransactions, int CreditTransactions, int DepositProfits)
    {
        public bool IsReferenced => DebitTransactions > 0 || CreditTransactions > 0 || DepositProfits > 0;
    }

    public interface IAccountsRepository
    {
        Task<IReadOnlyList<Account>> GetAllAsync();

        Task<int> AddAsync(Account account);

        Task<Account?> GetByIdAsync(int id);

        Task<Account?> GetByCodeAsync(string code);

        Task UpdateAsync(Account account);

        Task DeleteAsync(int id);

        Task<bool> IsReferencedAsync(int id);

        Task<AccountUsage> GetUsageAsync(int id);

        Task<bool> HasTransactionPairAsync(int debitAccountId, int creditAccountId);

        Task<int> MergeExpenseArticleAsync(int sourceId, int destinationId);
    }
}
