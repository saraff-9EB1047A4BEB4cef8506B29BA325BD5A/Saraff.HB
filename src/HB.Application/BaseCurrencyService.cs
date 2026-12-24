using System.ComponentModel;
using HB.Abstracts;
using HB.Domain;

namespace HB.Application
{
    [HbProxyRequired]
    public sealed class BaseCurrencyService : Component, IBaseCurrencyService
    {
        private readonly IAccountsRepository _accounts;

        [HbServiceRequired]
        public BaseCurrencyService(IAccountsRepository accounts) { _accounts = accounts; }

        public async Task<string?> GetActiveBaseCurrencyAsync()
        {
            var accounts = await _accounts.GetAllAsync().ConfigureAwait(false);
            var baseAccount = accounts.FirstOrDefault(a => a.Code == "1");
            if (baseAccount is null) return null;
            var sub = accounts
                .Where(a => a.ParentAccountId == baseAccount.Id)
                .OrderBy(a => a.Code, new NaturalCodeComparer())
                .LastOrDefault();
            return sub?.CurrencyCode;
        }
    }

    internal sealed class NaturalCodeComparer : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            var xs = (x ?? string.Empty).Split('.');
            var ys = (y ?? string.Empty).Split('.');
            int n = Math.Max(xs.Length, ys.Length);
            for (int i = 0; i < n; i++)
            {
                var a = i < xs.Length ? xs[i] : string.Empty;
                var b = i < ys.Length ? ys[i] : string.Empty;
                if (int.TryParse(a, out var ai) && int.TryParse(b, out var bi))
                {
                    if (ai != bi) return ai.CompareTo(bi);
                }
                else
                {
                    var c = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                }
            }
            return 0;
        }
    }
}
