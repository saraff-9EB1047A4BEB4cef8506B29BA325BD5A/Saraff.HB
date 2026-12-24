using HB.Abstracts;

[assembly: HbBindService(typeof(HB.Application.IAccountsService), typeof(HB.Application.AccountsService))]
[assembly: HbBindService(typeof(HB.Application.ITransactionsService), typeof(HB.Application.TransactionsService))]
[assembly: HbBindService(typeof(HB.Application.IPermissionService), typeof(HB.Application.PrincipalPermissionService))]
[assembly: HbBindService(typeof(HB.Application.IHbDataChangeNotifier), typeof(HB.Application.HbDataChangeNotifier))]
[assembly: HbBindService(typeof(HB.Application.ICurrencyBalanceService), typeof(HB.Application.CurrencyBalanceService))]
[assembly: HbBindService(typeof(HB.Application.IBaseCurrencyService), typeof(HB.Application.BaseCurrencyService))]
