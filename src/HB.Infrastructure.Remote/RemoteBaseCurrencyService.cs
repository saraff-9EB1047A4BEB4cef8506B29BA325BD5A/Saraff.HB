using HB.Application;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteBaseCurrencyService : RemoteClientBase, IBaseCurrencyService
    {
        public RemoteBaseCurrencyService(HttpClient http, HbTokenProvider tokens, string tablespace) : base(http, tokens, tablespace)
        {
        }

        public async Task<string?> GetActiveBaseCurrencyAsync()
        {
            var result = await GetAsync<BaseCurrencyResponse>("/api/base-currency").ConfigureAwait(false);
            return result?.Currency;
        }

        private sealed class BaseCurrencyResponse
        {
            public string? Currency { get; set; }
        }
    }
}
