using HB.Domain;
using HB.Localization;

namespace HB.Infrastructure.Reports;

internal enum OlapKind { Expenses, Profits, Ratio, CashBalance, Deposits, DepositMovement, DepositInterest }

internal readonly record struct Series(Account Currency, string? Category, int? CategoryId = null,
    string? Article = null, int? ArticleId = null);
internal readonly record struct Observation(Series Series, DateTime Date, decimal Amount);

internal sealed class OlapLedger(IReadOnlyList<Account> accounts, IReadOnlyList<Transaction> transactions)
{
    private readonly Dictionary<int, Account> _accounts = accounts.ToDictionary(a => a.Id);

    public IEnumerable<Observation> Read(OlapKind kind, DateTime? start, DateTime? end,
        bool detailExpenses = false, bool includeCalendar = true)
    {
        if (transactions.Count == 0) yield break;
        var calendar = new HashSet<Series>();
        foreach (var t in transactions)
        {
            if (!_accounts.TryGetValue(t.DebitAccountId, out var debit) ||
                !_accounts.TryGetValue(t.CreditAccountId, out var credit)) continue;

            bool expense = t.OperationKind == OperationKind.None && debit.Domain == AccountDomain.Currency && credit.Domain == AccountDomain.Expense;
            bool profit = t.OperationKind == OperationKind.None && debit.Domain == AccountDomain.Profit && credit.Domain == AccountDomain.Currency;
            Series series;
            decimal amount = t.Amount;
            switch (kind)
            {
                case OlapKind.Expenses when expense:
                    var parent = credit.ParentAccountId is int id ? _accounts.GetValueOrDefault(id) : null;
                    series = new(debit, parent?.Name ?? HbText.Get(HbKeys.Reports.Tree.Ungrouped), parent?.Id);
                    if (detailExpenses) series = series with { Article = credit.Name, ArticleId = credit.Id };
                    calendar.Add(series);
                    break;
                case OlapKind.Profits when profit:
                    series = new(credit, debit.Name, debit.Id);
                    calendar.Add(series);
                    break;
                case OlapKind.Ratio when profit || expense:
                    series = profit ? new(credit, HbText.Get(HbKeys.Olap.Category.Profit)) : new(debit, HbText.Get(HbKeys.Olap.Category.Expenses));
                    calendar.Add(series);
                    break;
                case OlapKind.CashBalance:
                    if (t.OperationKind == OperationKind.DepositInterest) continue;
                    var amounts = t.GetAccountAmounts();
                    if (debit.Domain == AccountDomain.Currency)
                        yield return new(new(debit, null), t.Date, -amounts.Debit);
                    if (credit.Domain != AccountDomain.Currency) continue;
                    series = new(credit, null);
                    if (profit) calendar.Add(series);
                    amount = amounts.Credit;
                    break;
                case OlapKind.Deposits or OlapKind.DepositMovement or OlapKind.DepositInterest:
                    bool withdrawal = t.OperationKind == OperationKind.DepositWithdrawal;
                    var currency = withdrawal ? credit : debit;
                    var deposit = withdrawal ? debit : credit;
                    if (currency.Domain != AccountDomain.Currency || deposit.Domain != AccountDomain.Deposit) continue;
                    series = new(currency, deposit.Name, deposit.Id);
                    if (t.OperationKind == OperationKind.DepositTopUp) calendar.Add(series);
                    if (t.OperationKind == OperationKind.DepositInterest && kind == OlapKind.DepositMovement ||
                        t.OperationKind != OperationKind.DepositInterest && kind == OlapKind.DepositInterest) continue;
                    if (withdrawal) amount = -amount;
                    else if (t.OperationKind is not (OperationKind.DepositTopUp or OperationKind.DepositInterest)) continue;
                    break;
                default:
                    continue;
            }
            yield return new(series, t.Date, amount);
        }

        if (!includeCalendar) yield break;

        // HBReporterHelper adds observations on month starts for historically used account pairs.
        var firstYear = start?.Year ?? transactions.Min(t => t.Date.Year);
        var lastYear = end?.Year ?? transactions.Max(t => t.Date.Year);
        var now = DateTime.Now;
        for (int year = firstYear; year <= Math.Min(lastYear, now.Year); year++)
            for (int month = 1; month <= 12; month++)
            {
                var day = new DateTime(year, month, 1);
                if (day >= now || day > end) yield break;
                if (day < start) continue;
                foreach (var series in calendar) yield return new(series, day, 0m);
            }
    }
}
