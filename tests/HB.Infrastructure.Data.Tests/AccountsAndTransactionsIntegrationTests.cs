using System.Diagnostics;
using HB.Domain;
using HB.Infrastructure.Data;
using HB.Infrastructure.Data.Entities;
using HB.Infrastructure.Data.Migration;
using HB.Infrastructure.Data.Repositories;
using LinqToDB;
using LinqToDB.Async;
using Microsoft.Data.SqlClient;
using Xunit;

namespace HB.Infrastructure.Data.Tests
{
    public sealed class AccountsAndTransactionsIntegrationTests : IAsyncLifetime
    {
        private const string MasterConnectionString = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
        private const string DatabaseName = "HB_Test_Slice";
        private const string DataDirectory = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-test";

        private readonly string _dataFilePath = Path.Combine(DataDirectory, DatabaseName + ".mdf");
        private readonly string _logFilePath = Path.Combine(DataDirectory, DatabaseName + "_log.ldf");
        private readonly string _databaseConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=" + DatabaseName + ";Integrated Security=true;TrustServerCertificate=true";

        public Task InitializeAsync()
        {
            EnsureLocalDb();

            var migrator = new DbMigrator(MasterConnectionString, DatabaseName, _dataFilePath, _logFilePath);
            migrator.Migrate();

            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            DropDatabase();
            CleanupFiles();
            return Task.CompletedTask;
        }

        [Fact]
        public async Task AccountsAndTransactions_RoundTrip()
        {
            using var connection = new HbDbConnection(_databaseConnectionString);
            var accounts = new AccountsRepository(connection);
            var transactions = new TransactionsRepository(connection);

            var groupId = await accounts.AddAsync(new Account
            {
                Code = "G1",
                Name = "Group One",
                Description = "group",
                Kind = AccountKind.Group
            });

            var articleId = await accounts.AddAsync(new Account
            {
                Code = "A1",
                Name = "Article One",
                Description = "article",
                Kind = AccountKind.Article
            });

            Assert.True(groupId > 0);
            Assert.True(articleId > 0);
            Assert.NotEqual(groupId, articleId);

            var transactionId = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18, 12, 0, 0),
                DebitAccountId = groupId,
                CreditAccountId = articleId,
                Amount = 123.4567m,
                Quantity = 2.5m,
                Comment = "test transaction"
            });

            Assert.True(transactionId > 0);

            var allAccounts = await accounts.GetAllAsync();
            Assert.Equal(2, allAccounts.Count);

            var group = await accounts.GetByCodeAsync("G1");
            Assert.NotNull(group);
            Assert.Equal(groupId, group!.Id);
            Assert.Equal("Group One", group.Name);
            Assert.Equal(AccountKind.Group, group.Kind);

            var article = await accounts.GetByIdAsync(articleId);
            Assert.NotNull(article);
            Assert.Equal("A1", article!.Code);
            Assert.Equal(AccountKind.Article, article.Kind);

            var allTransactions = await transactions.GetAllAsync();
            var transaction = Assert.Single(allTransactions);
            Assert.Equal(transactionId, transaction.Id);
            Assert.Equal(groupId, transaction.DebitAccountId);
            Assert.Equal(articleId, transaction.CreditAccountId);
            Assert.Equal(123.4567m, transaction.Amount);
            Assert.Equal(2.5m, transaction.Quantity);
            Assert.Equal("test transaction", transaction.Comment);
        }

        [Fact]
        public async Task Transactions_UpdateAndDelete()
        {
            using var connection = new HbDbConnection(_databaseConnectionString);
            var accounts = new AccountsRepository(connection);
            var transactions = new TransactionsRepository(connection);

            var groupId = await accounts.AddAsync(new Account { Code = "G1", Name = "Group One", Kind = AccountKind.Group });
            var articleId = await accounts.AddAsync(new Account { Code = "A1", Name = "Article One", Kind = AccountKind.Article });

            var id = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = groupId,
                CreditAccountId = articleId,
                Amount = 100m,
                Quantity = 1m
            });

            await transactions.UpdateAsync(new Transaction
            {
                Id = id,
                Date = new DateTime(2026, 9, 19),
                DebitAccountId = groupId,
                CreditAccountId = articleId,
                Amount = 250m,
                Quantity = 1m,
                Comment = "updated"
            });

            var updated = Assert.Single(await transactions.GetAllAsync());
            Assert.Equal(250m, updated.Amount);
            Assert.Equal(new DateTime(2026, 9, 19), updated.Date);
            Assert.Equal("updated", updated.Comment);

            await transactions.DeleteAsync(id);

            Assert.Empty(await transactions.GetAllAsync());
        }

        [Fact]
        public async Task Accounts_UpdateDeleteAndReferenceCheck()
        {
            using var connection = new HbDbConnection(_databaseConnectionString);
            var accounts = new AccountsRepository(connection);
            var transactions = new TransactionsRepository(connection);

            var groupId = await accounts.AddAsync(new Account { Code = "G1", Name = "Group One", Kind = AccountKind.Group });
            var articleId = await accounts.AddAsync(new Account { Code = "A1", Name = "Article One", Kind = AccountKind.Article, ParentAccountId = groupId });

            var article = await accounts.GetByIdAsync(articleId);
            Assert.NotNull(article);
            article!.Name = "Article Renamed";
            await accounts.UpdateAsync(article);
            Assert.Equal("Article Renamed", (await accounts.GetByIdAsync(articleId))!.Name);

            Assert.False(await accounts.IsReferencedAsync(articleId));

            var transactionId = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = groupId,
                CreditAccountId = articleId,
                Amount = 10m,
                Quantity = 1m
            });
            Assert.True(await accounts.IsReferencedAsync(articleId));
            Assert.True(await accounts.IsReferencedAsync(groupId));

            await transactions.DeleteAsync(transactionId);
            Assert.False(await accounts.IsReferencedAsync(articleId));

            await connection.DataConnection.InsertWithInt64IdentityAsync(new DepositProfitRecord
            {
                Date = new DateTime(2026, 9, 18),
                DepositAccountId = groupId,
                CurrencyAccountId = articleId,
                Amount = 5m
            });
            Assert.True(await accounts.IsReferencedAsync(groupId));
            Assert.True(await accounts.IsReferencedAsync(articleId));

            await connection.GetTable<DepositProfitRecord>().DeleteAsync();
            await accounts.DeleteAsync(articleId);
            await accounts.DeleteAsync(groupId);
            Assert.Empty(await accounts.GetAllAsync());
        }

        [Fact]
        public async Task Accounts_UsageAndMergeReassignsCredits()
        {
            using var connection = new HbDbConnection(_databaseConnectionString);
            var accounts = new AccountsRepository(connection);
            var transactions = new TransactionsRepository(connection);

            var groupId = await accounts.AddAsync(new Account { Code = "G1", Name = "Group", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            var sourceId = await accounts.AddAsync(new Account { Code = "G1.1", Name = "Source", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = groupId });
            var destinationId = await accounts.AddAsync(new Account { Code = "G1.2", Name = "Destination", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = groupId });
            var currencyId = await accounts.AddAsync(new Account { Code = "2.1", Name = "Currency", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });

            var transactionId = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currencyId,
                CreditAccountId = sourceId,
                Amount = 10m,
                Quantity = 1m,
                OperationKind = OperationKind.None
            });

            var sourceUsage = await accounts.GetUsageAsync(sourceId);
            Assert.Equal(0, sourceUsage.DebitTransactions);
            Assert.Equal(1, sourceUsage.CreditTransactions);
            Assert.Equal(0, sourceUsage.DepositProfits);
            Assert.True(sourceUsage.IsReferenced);

            var currencyUsage = await accounts.GetUsageAsync(currencyId);
            Assert.Equal(1, currencyUsage.DebitTransactions);
            Assert.Equal(0, currencyUsage.CreditTransactions);
            Assert.True(await accounts.HasTransactionPairAsync(currencyId, sourceId));
            Assert.False(await accounts.HasTransactionPairAsync(sourceId, destinationId));

            var updated = await accounts.MergeExpenseArticleAsync(sourceId, destinationId);
            Assert.Equal(1, updated);
            Assert.Null(await accounts.GetByIdAsync(sourceId));

            var transaction = Assert.Single(await transactions.GetAllAsync());
            Assert.Equal(transactionId, transaction.Id);
            Assert.Equal(currencyId, transaction.DebitAccountId);
            Assert.Equal(destinationId, transaction.CreditAccountId);

            await connection.DataConnection.InsertWithInt64IdentityAsync(new DepositProfitRecord
            {
                Date = new DateTime(2026, 9, 18),
                DepositAccountId = groupId,
                CurrencyAccountId = destinationId,
                Amount = 5m
            });
            var destinationUsage = await accounts.GetUsageAsync(destinationId);
            Assert.Equal(1, destinationUsage.CreditTransactions);
            Assert.Equal(1, destinationUsage.DepositProfits);

            await connection.GetTable<DepositProfitRecord>().DeleteAsync();
            await transactions.DeleteAsync(transactionId);
            await accounts.DeleteAsync(destinationId);
            await accounts.DeleteAsync(currencyId);
            await accounts.DeleteAsync(groupId);
            Assert.Empty(await accounts.GetAllAsync());
        }

        [Fact]
        public async Task Accounts_MergeRollsBackWhenDeleteFails()
        {
            using var connection = new HbDbConnection(_databaseConnectionString);
            var accounts = new AccountsRepository(connection);
            var transactions = new TransactionsRepository(connection);

            var sourceId = await accounts.AddAsync(new Account { Code = "S1", Name = "Source", Kind = AccountKind.Article, Domain = AccountDomain.Expense });
            var destinationId = await accounts.AddAsync(new Account { Code = "D1", Name = "Destination", Kind = AccountKind.Article, Domain = AccountDomain.Expense });
            var currencyId = await accounts.AddAsync(new Account { Code = "2.1", Name = "Currency", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });

            var creditTransactionId = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currencyId,
                CreditAccountId = sourceId,
                Amount = 10m,
                Quantity = 1m
            });
            var debitTransactionId = await transactions.AddAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = sourceId,
                CreditAccountId = currencyId,
                Amount = 5m,
                Quantity = 1m
            });

            await Assert.ThrowsAnyAsync<Exception>(() => accounts.MergeExpenseArticleAsync(sourceId, destinationId));

            Assert.NotNull(await accounts.GetByIdAsync(sourceId));
            var stored = (await transactions.GetAllAsync()).Single(t => t.Id == creditTransactionId);
            Assert.Equal(sourceId, stored.CreditAccountId);
            Assert.NotNull((await transactions.GetAllAsync()).SingleOrDefault(t => t.Id == debitTransactionId));

            await transactions.DeleteAsync(creditTransactionId);
            await transactions.DeleteAsync(debitTransactionId);
            await accounts.DeleteAsync(destinationId);
            await accounts.DeleteAsync(sourceId);
            await accounts.DeleteAsync(currencyId);
            Assert.Empty(await accounts.GetAllAsync());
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

        private void DropDatabase()
        {
            using var connection = new SqlConnection(MasterConnectionString);
            connection.Open();

            var sql = "IF DB_ID(N'" + DatabaseName + "') IS NOT NULL " +
                      "BEGIN ALTER DATABASE [" + DatabaseName + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                      "DROP DATABASE [" + DatabaseName + "]; END";

            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void CleanupFiles()
        {
            foreach (var path in new[] { _dataFilePath, _logFilePath })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
