using System.Diagnostics;
using HB.Application;
using HB.Bootstrap;
using HB.Domain;
using HB.Infrastructure.Data.Migration;

namespace HB.Client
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

            if (accounts.GetAccountsAsync().GetAwaiter().GetResult().Count == 0)
            {
                int cash = accounts.AddAccountAsync(new Account { Code = "CASH", Name = "Наличные", Kind = AccountKind.Article }).GetAwaiter().GetResult();
                int food = accounts.AddAccountAsync(new Account { Code = "FOOD", Name = "Продукты", Kind = AccountKind.Article }).GetAwaiter().GetResult();
                transactions.AddTransactionAsync(new Transaction
                {
                    Date = DateTime.Today,
                    DebitAccountId = cash,
                    CreditAccountId = food,
                    Amount = 1234.50m,
                    Quantity = 1m
                }).GetAwaiter().GetResult();
            }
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
