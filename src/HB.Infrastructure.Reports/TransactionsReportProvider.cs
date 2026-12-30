using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Reports
{
    public sealed class TransactionsReportProvider : Component, IHbReportProvider, IHbOlapReportProvider
    {
        private readonly IAccountsRepository _accounts;
        private readonly ITransactionsRepository _transactions;

        [HbServiceRequired]
        public TransactionsReportProvider(IAccountsRepository accounts, ITransactionsRepository transactions)
        {
            _accounts = accounts;
            _transactions = transactions;
        }

        public IHbReporter GetReporter(DateTime? startDate, DateTime? endDate)
        {
            startDate = ReportPeriod.Normalize(startDate);
            endDate = ReportPeriod.Normalize(endDate);
            if (startDate > endDate) throw new ArgumentException(HbText.Get(HbKeys.Errors.Report.StartAfterEnd));
            return new TransactionsReporter(_accounts, _transactions, startDate, endDate);
        }

        public IHbOlapReport[] GetOlapReports(HbOlapDetailLevel level, DateTime? startDate, DateTime? endDate)
        {
            if (!Enum.IsDefined(level)) throw new ArgumentOutOfRangeException(nameof(level));
            startDate = ReportPeriod.Normalize(startDate);
            endDate = ReportPeriod.Normalize(endDate);
            if (startDate > endDate) throw new ArgumentException(HbText.Get(HbKeys.Errors.Report.StartAfterEnd));
            var ledger = new Lazy<OlapLedger>(() => new OlapLedger(_accounts.GetAllAsync().GetAwaiter().GetResult(),
                _transactions.GetAllAsync().GetAwaiter().GetResult()));
            return Enum.GetValues<OlapKind>().Select(kind => (IHbOlapReport)new TransactionsOlapReport(
                kind, ledger, level, startDate, endDate)).ToArray();
        }
    }

    internal static class ReportPeriod
    {
        public static DateTime? Normalize(DateTime? value) =>
            value is DateTime date ? DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified) : null;
    }
}
