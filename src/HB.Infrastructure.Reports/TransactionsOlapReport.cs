using System.Globalization;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Reports;

internal sealed class TransactionsOlapReport(OlapKind kind, Lazy<OlapLedger> ledger, HbOlapDetailLevel level,
    DateTime? start, DateTime? end) : IHbOlapReport
{
    public string Code => kind switch
    {
        OlapKind.Expenses => "expenses",
        OlapKind.Profits => "profits",
        OlapKind.Ratio => "ratio",
        OlapKind.CashBalance => "cash-balance",
        OlapKind.Deposits => "deposits",
        OlapKind.DepositMovement => "deposit-movement",
        OlapKind.DepositInterest => "deposit-interest",
        _ => throw new ArgumentOutOfRangeException()
    };

    public string DimensionName => kind switch
    {
        OlapKind.Expenses => HbText.Get(HbKeys.Olap.Report.Expenses),
        OlapKind.Profits => HbText.Get(HbKeys.Olap.Report.Profits),
        OlapKind.Ratio => HbText.Get(HbKeys.Olap.Report.Ratio),
        OlapKind.CashBalance => HbText.Get(HbKeys.Olap.Report.CashBalance),
        OlapKind.Deposits => HbText.Get(HbKeys.Olap.Report.Deposits),
        OlapKind.DepositMovement => HbText.Get(HbKeys.Olap.Report.DepositMovement),
        OlapKind.DepositInterest => HbText.Get(HbKeys.Olap.Report.DepositInterest),
        _ => throw new ArgumentOutOfRangeException()
    };

    public HbOlapDetailLevel DetailLevel => level;
    public string[] RowFields => level switch
    {
        HbOlapDetailLevel.Year => [HbText.Get(HbKeys.Olap.Field.Year)],
        HbOlapDetailLevel.Quarter => [HbText.Get(HbKeys.Olap.Field.Year), HbText.Get(HbKeys.Olap.Field.Quarter)],
        _ when kind == OlapKind.CashBalance => [HbText.Get(HbKeys.Olap.Field.Year), HbText.Get(HbKeys.Olap.Field.Quarter),
            HbText.Get(HbKeys.Olap.Field.Month), HbText.Get(HbKeys.Olap.Field.Day)],
        _ => [HbText.Get(HbKeys.Olap.Field.Year), HbText.Get(HbKeys.Olap.Field.Quarter), HbText.Get(HbKeys.Olap.Field.Month)]
    };
    public string[] ColumnFields => kind switch
    {
        OlapKind.Expenses => [HbText.Get(HbKeys.Olap.Field.Currency), HbText.Get(HbKeys.Olap.Field.ExpenseCategory)],
        OlapKind.Profits => [HbText.Get(HbKeys.Olap.Field.Currency), HbText.Get(HbKeys.Olap.Field.IncomeName)],
        OlapKind.Ratio => [HbText.Get(HbKeys.Olap.Field.Currency), HbText.Get(HbKeys.Olap.Field.Type)],
        OlapKind.CashBalance => [HbText.Get(HbKeys.Olap.Field.Currency)],
        _ => [HbText.Get(HbKeys.Olap.Field.Currency), HbText.Get(HbKeys.Olap.Field.Deposit)]
    };
    public string[] PageFields => [];
    public string DataField => kind == OlapKind.CashBalance
        ? HbText.Get(HbKeys.Olap.Field.Balance)
        : HbText.Get(HbKeys.Olap.Field.Total);
    public HbOlapConsolidationFunction ConsolidationFunction => kind == OlapKind.CashBalance
        ? HbOlapConsolidationFunction.Avg : HbOlapConsolidationFunction.Sum;

    public IReadOnlyList<OlapRowDto> GetData()
    {
        var facts = ledger.Value.Read(kind, start, end).Where(f => !end.HasValue ||
            (end.Value.TimeOfDay == TimeSpan.Zero ? f.Date.Date : f.Date) <= end.Value);
        if (kind is OlapKind.CashBalance or OlapKind.Deposits) facts = ClosingBalances(facts);
        var cells = facts.Where(f => !start.HasValue || f.Date >= start.Value)
            .GroupBy(f => (f.Series, Period: Period(f.Date)))
            .OrderBy(g => g.Key.Period).ThenBy(g => g.Key.Series.Currency.Id)
            .ThenBy(g => g.Key.Series.Category, StringComparer.Ordinal).ThenBy(g => g.Key.Series.CategoryId);
        var rows = new List<OlapRowDto>();
        foreach (var cell in cells)
        {
            var value = kind switch
            {
                OlapKind.CashBalance => cell.Average(f => f.Amount),
                OlapKind.Deposits => cell.MaxBy(f => f.Date).Amount,
                _ => cell.Sum(f => f.Amount)
            };
            if (kind == OlapKind.Deposits && value == 0m) continue;
            var (series, date) = cell.Key;
            var currency = string.IsNullOrWhiteSpace(series.Currency.CurrencyCode) ? series.Currency.Name : series.Currency.CurrencyCode;
            rows.Add(new OlapRowDto { RowHeaders = Headers(date), ColumnHeaders = series.Category == null
                ? [currency] : [currency, series.Category], Value = value });
        }
        return rows;
    }

    public OlapExportDto GetExportData()
    {
        bool cash = kind == OlapKind.CashBalance;
        bool deposits = kind == OlapKind.Deposits;
        bool expenses = kind == OlapKind.Expenses;
        var export = new OlapExportDto
        {
            RowFields = cash
                ? [HbText.Get(HbKeys.Olap.Field.Year), HbText.Get(HbKeys.Olap.Field.Quarter),
                    HbText.Get(HbKeys.Olap.Field.Month), HbText.Get(HbKeys.Olap.Field.Day)]
                : [HbText.Get(HbKeys.Olap.Field.Year), HbText.Get(HbKeys.Olap.Field.Quarter), HbText.Get(HbKeys.Olap.Field.Month)],
            ColumnFields = expenses ? [.. ColumnFields, HbText.Get(HbKeys.Tree.Form.ExpenseName)] : ColumnFields,
            PageFields = PageFields
        };

        var facts = ledger.Value.Read(kind, start, end, detailExpenses: expenses, includeCalendar: !deposits)
            .Where(f => !end.HasValue || (end.Value.TimeOfDay == TimeSpan.Zero ? f.Date.Date : f.Date) <= end.Value);
        if (deposits) facts = DepositSnapshots(facts);
        else
        {
            if (cash) facts = ClosingBalances(facts);
            facts = facts.Where(f => !start.HasValue || f.Date >= start.Value)
                .GroupBy(f => (f.Series, Date: cash ? f.Date.Date : FirstOfMonth(f.Date)))
                .Select(g => new Observation(g.Key.Series, g.Key.Date, g.Sum(f => f.Amount)));
        }

        foreach (var fact in facts.OrderBy(f => f.Date).ThenBy(f => f.Series.Currency.Id)
                     .ThenBy(f => f.Series.Category, StringComparer.Ordinal).ThenBy(f => f.Series.CategoryId)
                     .ThenBy(f => f.Series.Article, StringComparer.Ordinal).ThenBy(f => f.Series.ArticleId))
        {
            var (series, date, value) = fact;
            var currency = string.IsNullOrWhiteSpace(series.Currency.CurrencyCode) ? series.Currency.Name : series.Currency.CurrencyCode;
            export.Rows.Add(new OlapRowDto
            {
                RowHeaders = Headers(date, export.RowFields.Length),
                ColumnHeaders = expenses ? [currency, series.Category!, series.Article!]
                    : series.Category == null ? [currency] : [currency, series.Category],
                Value = value
            });
        }
        return export;
    }

    private IEnumerable<Observation> DepositSnapshots(IEnumerable<Observation> facts)
    {
        var byDeposit = facts.ToLookup(f => f.Series);
        if (byDeposit.Count == 0) yield break;

        var today = DateTime.Today;
        var latest = byDeposit.SelectMany(g => g).Max(f => f.Date);
        var lastMonth = FirstOfMonth(end ?? (latest > today ? latest : today));

        foreach (var deposit in byDeposit)
        {
            var firstPosting = deposit.Min(f => f.Date);
            var firstMonth = FirstOfMonth(start is { } from && from > firstPosting ? from : firstPosting);
            var balance = start.HasValue ? deposit.Where(f => f.Date < start.Value).Sum(f => f.Amount) : 0m;
            var movements = deposit.Where(f => !start.HasValue || f.Date >= start.Value)
                .GroupBy(f => FirstOfMonth(f.Date)).ToDictionary(g => g.Key, g => g.Sum(f => f.Amount));

            // A zero in a month with postings is a snapshot too; do not extend inactive zero series.
            for (var month = firstMonth; month <= lastMonth; month = month.AddMonths(1))
            {
                bool hasMovement = movements.TryGetValue(month, out var movement);
                balance += movement;
                if (balance != 0m || hasMovement) yield return new(deposit.Key, month, balance);
                if (month == lastMonth) break;
            }
        }
    }

    private static DateTime FirstOfMonth(DateTime date) => new(date.Year, date.Month, 1);

    private static IEnumerable<Observation> ClosingBalances(IEnumerable<Observation> facts)
    {
        foreach (var series in facts.GroupBy(f => f.Series))
        {
            decimal balance = 0;
            foreach (var day in series.GroupBy(f => f.Date.Date).OrderBy(g => g.Key))
            {
                balance += day.Sum(f => f.Amount);
                yield return new(series.Key, day.Max(f => f.Date), balance);
            }
        }
    }

    private DateTime Period(DateTime date) => level switch
    {
        HbOlapDetailLevel.Year => new(date.Year, 1, 1),
        HbOlapDetailLevel.Quarter => new(date.Year, (date.Month - 1) / 3 * 3 + 1, 1),
        _ when kind == OlapKind.CashBalance => date.Date,
        _ => new(date.Year, date.Month, 1)
    };

    private string[] Headers(DateTime date) => Headers(date, RowFields.Length);

    private static string[] Headers(DateTime date, int count)
    {
        int[] parts = [date.Year, (date.Month - 1) / 3 + 1, date.Month, date.Day];
        return parts.Take(count).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
    }

    public void Dispose() { }
}
