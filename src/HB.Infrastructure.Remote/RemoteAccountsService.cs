using System.Net;
using System.Text.Json;
using HB.Application;
using HB.Contracts;
using HB.Domain;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteAccountsService : RemoteClientBase, IAccountsService
    {
        public RemoteAccountsService(HttpClient http, HbTokenProvider tokens, string tablespace)
            : base(http, tokens, tablespace)
        {
        }

        public async Task<IReadOnlyList<Account>> GetAccountsAsync()
        {
            return await GetAsync<List<Account>>("/api/accounts").ConfigureAwait(false);
        }

        public async Task<int> AddAccountAsync(Account account)
        {
            return await PostAsync<int>("/api/accounts", account).ConfigureAwait(false);
        }

        public async Task<Account?> GetAccountAsync(int id)
        {
            using var response = await SendAsync(HttpMethod.Get, "/api/accounts/" + id).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<Account>(stream, Json).ConfigureAwait(false);
        }

        public async Task UpdateAccountAsync(Account account)
        {
            await PutAsync("/api/accounts/" + account.Id, account).ConfigureAwait(false);
        }

        public async Task DeleteAccountAsync(int id)
        {
            await DeleteAsync("/api/accounts/" + id).ConfigureAwait(false);
        }

        public async Task<int> MergeExpenseArticlesAsync(int sourceAccountId, int destinationAccountId)
        {
            return await PostAsync<int>("/api/accounts/" + sourceAccountId + "/merge",
                new MergeExpenseArticleRequest { DestinationId = destinationAccountId }).ConfigureAwait(false);
        }

        public async Task MoveExpenseArticleAsync(int articleAccountId, int targetGroupId)
        {
            await PostAsync("/api/accounts/" + articleAccountId + "/move",
                new MoveExpenseArticleRequest { GroupId = targetGroupId }).ConfigureAwait(false);
        }
    }
}
