using HB.Abstracts;

[assembly: HbBindService(typeof(HB.Application.IAccountsRepository), typeof(HB.Infrastructure.Data.Repositories.AccountsRepository))]
[assembly: HbBindService(typeof(HB.Application.ITransactionsRepository), typeof(HB.Infrastructure.Data.Repositories.TransactionsRepository))]
[assembly: HbBindService(typeof(HB.Application.IUnitOfWork), typeof(HB.Infrastructure.Data.Linq2DbUnitOfWork))]
