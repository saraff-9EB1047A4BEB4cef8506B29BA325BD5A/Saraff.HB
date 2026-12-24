using HB.Application;
using HB.Contracts;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteCurrencyBalanceService : RemoteClientBase, ICurrencyBalanceService
    {
        public RemoteCurrencyBalanceService(HttpClient http, HbTokenProvider tokens, string tablespace) : base(http, tokens, tablespace)
        {
        }

        public async Task<IReadOnlyList<CurrencyBalance>> GetBalancesAsync(DateTime? asOf = null)
        {
            return await GetAsync<List<CurrencyBalance>>("/api/balances").ConfigureAwait(false);
        }
    }
}
