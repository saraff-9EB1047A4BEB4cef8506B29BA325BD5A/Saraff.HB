using System.Diagnostics;
using HB.Application;
using HB.Bootstrap;
using HB.Domain;
using HB.Infrastructure.Data.Migration;

namespace HB.Client.Tree
{
    public static class DemoSeeder
    {
        public static void Seed(string master, string systemDb, string systemCs, string tenantDb, string tenantCs, string tablespaceName, string dataDir)
        {
            EnsureLocalDb();

            var system = new SystemDbInitializer(master, systemDb, Path.Combine(dataDir, systemDb + ".mdf"), Path.Combine(dataDir, systemDb + "_log.ldf"));
            system.Initialize();
            system.SeedAdmin("admin", "admin123");
            system.SeedTablespace(tablespaceName, tenantCs);

            var tenant = new DbMigrator(master, tenantDb, Path.Combine(dataDir, tenantDb + ".mdf"), Path.Combine(dataDir, tenantDb + "_log.ldf"));
            tenant.Migrate();

            using var factory = HbBootstrap.CreateSessionFactory(systemCs);
            using var session = factory.Open("admin", "admin123", tablespaceName);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();

            if (accounts.GetAccountsAsync().GetAwaiter().GetResult().Count > 0)
            {
                return;
            }

            int expenseRoot = accounts.AddAccountAsync(new Account { Code = "20", Name = "расходы", Kind = AccountKind.Group, Domain = AccountDomain.Expense }).GetAwaiter().GetResult();
            int foodGroup = accounts.AddAccountAsync(new Account { Code = "20.1", Name = "Продукты", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = expenseRoot }).GetAwaiter().GetResult();
            int pasta = accounts.AddAccountAsync(new Account { Code = "20.1.1", Name = "Макароны", Kind = AccountKind.Article, Domain = AccountDomain.Expense, CurrencyCode = "BYN", ParentAccountId = foodGroup }).GetAwaiter().GetResult();
            int milk = accounts.AddAccountAsync(new Account { Code = "20.1.2", Name = "Молоко", Kind = AccountKind.Article, Domain = AccountDomain.Expense, CurrencyCode = "BYN", ParentAccountId = foodGroup }).GetAwaiter().GetResult();
            int transportGroup = accounts.AddAccountAsync(new Account { Code = "20.2", Name = "Транспорт", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = expenseRoot }).GetAwaiter().GetResult();
            int fuel = accounts.AddAccountAsync(new Account { Code = "20.2.1", Name = "Бензин", Kind = AccountKind.Article, Domain = AccountDomain.Expense, CurrencyCode = "BYN", ParentAccountId = transportGroup }).GetAwaiter().GetResult();

            int salary = accounts.AddAccountAsync(new Account { Code = "10", Name = "Зарплата", Kind = AccountKind.Article, Domain = AccountDomain.Profit, CurrencyCode = "BYN" }).GetAwaiter().GetResult();

            int baseGroup = accounts.AddAccountAsync(new Account { Code = "1", Name = "Базовая валюта", Kind = AccountKind.Group, Domain = AccountDomain.Currency }).GetAwaiter().GetResult();
            accounts.AddAccountAsync(new Account { Code = "1.1", Name = "Белорусский рубль (старый)", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYR", ParentAccountId = baseGroup }).GetAwaiter().GetResult();
            int byn = accounts.AddAccountAsync(new Account { Code = "1.2", Name = "Белорусский рубль", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN", ParentAccountId = baseGroup }).GetAwaiter().GetResult();

            int foreignGroup = accounts.AddAccountAsync(new Account { Code = "2", Name = "Иностранная валюта", Kind = AccountKind.Group, Domain = AccountDomain.Currency }).GetAwaiter().GetResult();
            int usd = accounts.AddAccountAsync(new Account { Code = "2.1", Name = "Доллар США", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD", ParentAccountId = foreignGroup }).GetAwaiter().GetResult();
            accounts.AddAccountAsync(new Account { Code = "2.2", Name = "Евро", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "EUR", ParentAccountId = foreignGroup }).GetAwaiter().GetResult();
            const string depositName = "Сберегательный вклад";
            int deposit = accounts.AddAccountAsync(new Account { Code = "3.1", Name = depositName, Kind = AccountKind.Article, Domain = AccountDomain.Deposit }).GetAwaiter().GetResult();
            var debtor = new Account { Code = "6.1", Name = "Дебитор", Kind = AccountKind.Article, Domain = AccountDomain.Liability };
            debtor.Id = accounts.AddAccountAsync(debtor).GetAwaiter().GetResult();
            var creditor = new Account { Code = "7.1", Name = "Кредитор", Kind = AccountKind.Article, Domain = AccountDomain.Liability };
            creditor.Id = accounts.AddAccountAsync(creditor).GetAwaiter().GetResult();

            var today = DateTime.Today;
            var prev = today.AddMonths(-1);

            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 6), DebitAccountId = byn, CreditAccountId = pasta, Amount = 120.5m, Quantity = 1m }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 10), DebitAccountId = byn, CreditAccountId = milk, Amount = 45m, Quantity = 1m }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(prev.Year, prev.Month, 15), DebitAccountId = byn, CreditAccountId = fuel, Amount = 200m, Quantity = 1m }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 5), DebitAccountId = salary, CreditAccountId = byn, Amount = 1000m, Quantity = 1m }).GetAwaiter().GetResult();

            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 7), DebitAccountId = byn, CreditAccountId = usd, Amount = 100m, Quantity = 1m, OperationKind = OperationKind.Purchase }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 8), DebitAccountId = usd, CreditAccountId = byn, Amount = 40m, Quantity = 1m, OperationKind = OperationKind.Sale }).GetAwaiter().GetResult();

            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 9), DebitAccountId = byn, CreditAccountId = deposit, Amount = 10m, Quantity = 1m, OperationKind = OperationKind.DepositTopUp, CounterpartyName = depositName }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 11), DebitAccountId = byn, CreditAccountId = deposit, Amount = 10m, Quantity = 1m, OperationKind = OperationKind.DepositInterest, CounterpartyName = depositName }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 13), DebitAccountId = creditor.Id, CreditAccountId = byn, Amount = 10m, Quantity = 1m, OperationKind = OperationKind.Payable, CounterpartyName = creditor.Name }).GetAwaiter().GetResult();
            transactions.AddTransactionAsync(new Transaction { Date = new DateTime(today.Year, today.Month, 14), DebitAccountId = byn, CreditAccountId = debtor.Id, Amount = 10m, Quantity = 1m, OperationKind = OperationKind.Receivable, CounterpartyName = debtor.Name }).GetAwaiter().GetResult();
        }

        private static void EnsureLocalDb()
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "sqllocaldb",
                Arguments = "start MSSQLLocalDB",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            process?.WaitForExit();
        }
    }
}
