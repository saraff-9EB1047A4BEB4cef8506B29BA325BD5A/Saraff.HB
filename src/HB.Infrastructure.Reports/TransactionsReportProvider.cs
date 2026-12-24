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
            return new TransactionsReporter(_accounts, _transactions, startDate, endDate);
        }

        public IHbOlapReport[] GetOlapReports(HbOlapDetailLevel level, DateTime? startDate, DateTime? endDate)
        {
            if (!Enum.IsDefined(level)) throw new ArgumentOutOfRangeException(nameof(level));
            if (startDate > endDate) throw new ArgumentException(HbText.Get(HbKeys.Errors.Report.StartAfterEnd));
            var ledger = new Lazy<OlapLedger>(() => new OlapLedger(_accounts.GetAllAsync().GetAwaiter().GetResult(),
                _transactions.GetAllAsync().GetAwaiter().GetResult()));
            return Enum.GetValues<OlapKind>().Select(kind => (IHbOlapReport)new TransactionsOlapReport(
                kind, ledger, level, startDate, endDate)).ToArray();
        }
    }
}
