using HB.Abstracts;

[assembly: HbBindService(typeof(HB.Contracts.IHbReportProvider), typeof(HB.Infrastructure.Reports.TransactionsReportProvider))]
[assembly: HbBindService(typeof(HB.Contracts.IHbOlapReportProvider), typeof(HB.Infrastructure.Reports.TransactionsReportProvider))]
