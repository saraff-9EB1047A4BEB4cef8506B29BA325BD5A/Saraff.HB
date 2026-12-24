using System.ComponentModel;
using HB.Abstracts;
using HB.Contracts;
using HB.Domain;

namespace HB.Application
{
    [HbProxyRequired]
    public sealed class CurrencyBalanceService : Component, ICurrencyBalanceService
    {
        private readonly IAccountsRepository _accounts;
        private readonly ITransactionsRepository _transactions;

        [HbServiceRequired]
        public CurrencyBalanceService(IAccountsRepository accounts, ITransactionsRepository transactions)
        {
            _accounts = accounts;
            _transactions = transactions;
        }

        public async Task<IReadOnlyList<CurrencyBalance>> GetBalancesAsync(DateTime? asOf = null)
        {
            var accounts = await _accounts.GetAllAsync().ConfigureAwait(false);
            var map = accounts.ToDictionary(a => a.Id);
            var transactions = await _transactions.GetAllAsync().ConfigureAwait(false);
            var end = asOf ?? DateTime.MaxValue;

            var totals = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in transactions)
            {
                if (t.Date > end)
                {
                    continue;
                }

                var (debitAmount, creditAmount) = t.GetAccountAmounts();
                if (map.TryGetValue(t.DebitAccountId, out var debit) && debit.Domain == AccountDomain.Currency && !string.IsNullOrEmpty(debit.CurrencyCode))
                {
                    totals[debit.CurrencyCode!] = totals.GetValueOrDefault(debit.CurrencyCode!) - debitAmount;
                }

                if (map.TryGetValue(t.CreditAccountId, out var credit) && credit.Domain == AccountDomain.Currency && !string.IsNullOrEmpty(credit.CurrencyCode))
                {
                    totals[credit.CurrencyCode!] = totals.GetValueOrDefault(credit.CurrencyCode!) + creditAmount;
                }
            }

            return totals
                .Where(kv => kv.Value != 0m)
                .Select(kv => new CurrencyBalance { Currency = kv.Key, Amount = kv.Value })
                .ToList();
        }
    }
}
