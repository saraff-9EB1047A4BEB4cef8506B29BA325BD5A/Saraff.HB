using HB.Domain;

namespace HB.Application
{
    public interface IAccountsService
    {
        Task<IReadOnlyList<Account>> GetAccountsAsync();

        Task<int> AddAccountAsync(Account account);

        Task<Account?> GetAccountAsync(int id);

        Task UpdateAccountAsync(Account account);

        Task DeleteAccountAsync(int id);

        Task<int> MergeExpenseArticlesAsync(int sourceAccountId, int destinationAccountId);

        Task MoveExpenseArticleAsync(int articleAccountId, int targetGroupId);
    }
}
