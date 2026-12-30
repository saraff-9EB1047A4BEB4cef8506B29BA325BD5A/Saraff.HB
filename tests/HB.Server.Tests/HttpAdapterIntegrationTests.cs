using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using HB.Domain;
using HB.Infrastructure.Data.Migration;
using HB.Infrastructure.Remote;
using HB.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Microsoft.Data.SqlClient;
using Xunit;

namespace HB.Server.Tests
{
    public sealed partial class HttpAdapterIntegrationTests : IAsyncLifetime
    {
        private const string Master = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
        private const string SystemDb = "HB_System_Http";
        private const string TenantDb = "HB_Tenant_Http";
        private const string Tablespace = "http_work";
        private const string DataDir = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-http";
        private const string Password = "admin123";
        private const string JwtKey = "HbTests-Signing-Key-0123456789-0123456789-ABCDEF";

        private static readonly string SystemCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + SystemDb + ";Integrated Security=true;TrustServerCertificate=true";
        private static readonly string TenantCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + TenantDb + ";Integrated Security=true;TrustServerCertificate=true";

        private WebApplication _app = null!;

        public async Task InitializeAsync()
        {
            EnsureLocalDb();
            Seed();

            _app = Program.BuildApp(new[] { "SystemConnectionString=" + SystemCs, "Jwt:Key=" + JwtKey });
            _app.Urls.Add("http://127.0.0.1:0");
            await _app.StartAsync();
        }

        public async Task DisposeAsync()
        {
            if (_app is not null)
            {
                await _app.StopAsync();
                ((IDisposable)_app).Dispose();
            }

            DropDatabase(TenantDb);
            DropDatabase(SystemDb);
            SqlConnection.ClearAllPools();
            CleanupFiles();
        }

        [Fact]
        public async Task RemoteSession_RoundTrips_AccountsTransactionsAndReport()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            using var session = sessionFactory.Open("admin", Password, Tablespace);

            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var reportProvider = session.GetService<IHbReportProvider>();

            int cash = await accounts.AddAccountAsync(new Account { Code = "CASH", Name = "Наличные", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN" });
            int food = await accounts.AddAccountAsync(new Account { Code = "FOOD", Name = "Продукты", Kind = AccountKind.Article, Domain = AccountDomain.Expense });

            Assert.True(cash > 0);
            Assert.True(food > 0);

            var list = await accounts.GetAccountsAsync();
            Assert.Equal(2, list.Count);

            long tx = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = cash,
                CreditAccountId = food,
                Amount = 100m,
                Quantity = 1m
            });
            Assert.True(tx > 0);

            var txList = await transactions.GetTransactionsAsync();
            Assert.Single(txList);

            using var reporter = reportProvider.GetReporter(null, null);
            var nodes = reporter.GetReportNodes(null);
            var expenses = Assert.Single(nodes, n => n.Name == "Расходы");
            Assert.Contains(reporter.GetReportNodes(expenses.Path), n => n.Name == "BYN" && n.Sum == 100m);

        }

        [Fact]
        public async Task RemoteOlap_MatchesLegacyReports()
        {
            using var factory = new HbRemoteSessionFactory(_app.Urls.First());
            using var session = factory.Open("admin", Password, Tablespace);
            await HB.Tests.OlapRegression.VerifyAsync(session);
        }

        [Fact]
        public void RemoteCurrencyProviders_AreAvailableOverHttp()
        {
            using var factory = new HbRemoteSessionFactory(_app.Urls.First());
            factory.Login("admin", Password);

            var catalog = (ICurrencyProviderCatalog)factory.GetSystemService(typeof(ICurrencyProviderCatalog));
            Assert.Equal(2, catalog.Providers.Count);
            Assert.All(catalog.Providers, p => Assert.False(string.IsNullOrWhiteSpace(p.Name)));

            var settingsService = (ICurrencySettingsService)factory.GetSystemService(typeof(ICurrencySettingsService));
            var settings = settingsService.Load();
            settingsService.Save(settings);
            Assert.NotNull(settings);
        }

        [Fact]
        public async Task RemoteReport_FiltersRootAndChildrenByOptionalPeriod()
        {
            using var factory = new HbRemoteSessionFactory(_app.Urls.First());
            using var session = factory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var provider = session.GetService<IHbReportProvider>();
            var olapProvider = session.GetService<IHbOlapReportProvider>();
            const string name = "Cash & savings";
            int debit = await accounts.AddAccountAsync(new Account { Code = "CASH", Name = name, Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });
            int credit = await accounts.AddAccountAsync(new Account { Code = "FOOD", Name = "Food", Kind = AccountKind.Article, Domain = AccountDomain.Expense });
            var middle = new DateTime(2026, 9, 18);
            foreach (var (offset, amount) in new[] { (-1, 10m), (0, 20m), (1, 40m) })
            {
                await transactions.AddTransactionAsync(new Transaction
                {
                    Date = middle.AddDays(offset), DebitAccountId = debit, CreditAccountId = credit,
                    Amount = amount, Quantity = 1m
                });
            }

            AssertPeriod(middle, middle, 20m);
            AssertPeriod(DateTime.SpecifyKind(middle, DateTimeKind.Local), DateTime.SpecifyKind(middle, DateTimeKind.Local), 20m);
            AssertPeriod(middle, null, 60m);
            AssertPeriod(null, middle, 30m);
            AssertPeriod(null, null, 70m);

            AssertOlapPeriod(middle, middle, 20m);
            AssertOlapPeriod(new DateTime(2026, 9, 18, 23, 0, 0), new DateTime(2026, 9, 18, 1, 0, 0), 20m);
            AssertOlapPeriod(middle, null, 60m);
            AssertOlapPeriod(null, middle, 30m);
            AssertOlapPeriod(null, null, 70m);

            using var client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            var (token, _) = await LoginRawAsync(client, "admin", Password);
            var queryDate = Uri.EscapeDataString("2026-09-18T00:00:00.0000000+03:00");
            using var response = await SendAsync(client, HttpMethod.Get,
                $"/api/report?path=expenses&start={queryDate}&end={queryDate}", token, Tablespace);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var currencyNode = Assert.Single(document.RootElement.EnumerateArray());
            Assert.Equal(20m, currencyNode.GetProperty("sum").GetDecimal());

            using var reversed = await SendAsync(client, HttpMethod.Get,
                "/api/report?start=2026-09-19&end=2026-09-18", token, Tablespace);
            Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);

            using var olapResponse = await SendAsync(client, HttpMethod.Get,
                $"/api/olap?level={(int)HbOlapDetailLevel.Month}&code=expenses&start={queryDate}&end={queryDate}",
                token, Tablespace);
            Assert.Equal(HttpStatusCode.OK, olapResponse.StatusCode);
            using var olapDocument = JsonDocument.Parse(await olapResponse.Content.ReadAsStringAsync());
            Assert.Equal(20m, olapDocument.RootElement.GetProperty("rows").EnumerateArray()
                .Sum(r => r.GetProperty("value").GetDecimal()));

            void AssertPeriod(DateTime? start, DateTime? end, decimal expected)
            {
                using var reporter = provider.GetReporter(start, end);
                var expenses = Assert.Single(reporter.GetReportNodes(null), n => n.Name == "Расходы");
                var currency = Assert.Single(reporter.GetReportNodes(expenses.Path));
                Assert.Equal("USD", currency.Name);
                Assert.Equal(expected, currency.Sum);
                var group = Assert.Single(reporter.GetReportNodes(currency.Path));
                var article = Assert.Single(reporter.GetReportNodes(group.Path));
                Assert.Equal(expected, reporter.GetReportNodes(article.Path).Sum(n => n.Sum));
            }

            void AssertOlapPeriod(DateTime? start, DateTime? end, decimal expected)
            {
                var reports = olapProvider.GetOlapReports(HbOlapDetailLevel.Month, start, end);
                try
                {
                    var expenses = Assert.Single(reports, r => r.Code == "expenses");
                    Assert.Equal(expected, expenses.GetData().Sum(r => r.Value));
                }
                finally
                {
                    foreach (var report in reports) report.Dispose();
                }
            }
        }

        [Fact]
        public async Task RemoteSession_IncomeChangesUpdateCurrencyBalances()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            using var session = sessionFactory.Open("admin", Password, Tablespace);

            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var balances = session.GetService<ICurrencyBalanceService>();

            int salary = await accounts.AddAccountAsync(new Account { Code = "30.1", Name = "Зарплата", Kind = AccountKind.Article, Domain = AccountDomain.Profit });
            int bonus = await accounts.AddAccountAsync(new Account { Code = "30.2", Name = "Премия", Kind = AccountKind.Article, Domain = AccountDomain.Profit });
            int byn = await accounts.AddAccountAsync(new Account { Code = "1.1", Name = "Белорусский рубль", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN" });
            int usd = await accounts.AddAccountAsync(new Account { Code = "2.1", Name = "Доллар США", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });

            long id = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = salary,
                CreditAccountId = byn,
                Amount = 100m,
                Quantity = 1m
            });
            var addedBalance = Assert.Single(await balances.GetBalancesAsync());
            Assert.Equal("BYN", addedBalance.Currency);
            Assert.Equal(100m, addedBalance.Amount);

            var newDate = new DateTime(2026, 10, 1);
            await transactions.UpdateTransactionAsync(new Transaction
            {
                Id = id,
                Date = newDate,
                DebitAccountId = bonus,
                CreditAccountId = usd,
                Amount = 300m,
                Quantity = 1m
            });

            var updated = Assert.Single(await transactions.GetTransactionsAsync(), t => t.Id == id);
            Assert.Equal(newDate, updated.Date);
            Assert.Equal(bonus, updated.DebitAccountId);
            Assert.Equal(usd, updated.CreditAccountId);
            Assert.Equal(300m, updated.Amount);
            var updatedBalance = Assert.Single(await balances.GetBalancesAsync());
            Assert.Equal("USD", updatedBalance.Currency);
            Assert.Equal(300m, updatedBalance.Amount);

            await transactions.DeleteTransactionAsync(id);

            Assert.DoesNotContain(await transactions.GetTransactionsAsync(), t => t.Id == id);
            Assert.Empty(await balances.GetBalancesAsync());
            Assert.Equal(4, (await accounts.GetAccountsAsync()).Count);
        }

        [Fact]
        public async Task HttpTransactions_PreserveExactDecimalTokens()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            using var session = sessionFactory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            int cash = await accounts.AddAccountAsync(new Account
            {
                Code = "EXACT1", Name = "Cash", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN"
            });
            int expense = await accounts.AddAccountAsync(new Account
            {
                Code = "EXACT2", Name = "Expense", Kind = AccountKind.Article, Domain = AccountDomain.Expense
            });

            using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
            using var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { user = "admin", password = Password });
            loginResponse.EnsureSuccessStatusCode();
            using var loginDocument = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
            var token = loginDocument.RootElement.GetProperty("token").GetString();

            using var create = new HttpRequestMessage(HttpMethod.Post, "/api/transactions")
            {
                Content = new StringContent(
                    "{\"date\":\"2026-09-18T12:00:00\",\"debitAccountId\":" + cash
                    + ",\"creditAccountId\":" + expense
                    + ",\"amount\":1000000000000.0001,\"quantity\":1,\"comment\":\"exact\",\"operationKind\":0,\"counterpartyName\":null}",
                    Encoding.UTF8,
                    "application/json")
            };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            create.Headers.Add("X-Hb-Tablespace", Tablespace);
            using var createResponse = await client.SendAsync(create);
            createResponse.EnsureSuccessStatusCode();

            using var list = new HttpRequestMessage(HttpMethod.Get, "/api/transactions");
            list.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            list.Headers.Add("X-Hb-Tablespace", Tablespace);
            using var listResponse = await client.SendAsync(list);
            listResponse.EnsureSuccessStatusCode();
            using var listDocument = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync());
            var stored = Assert.Single(listDocument.RootElement.EnumerateArray());
            Assert.Equal("1000000000000.0001", stored.GetProperty("amountText").GetString());
            Assert.Equal("1", stored.GetProperty("quantityText").GetString());
        }

        [Fact]
        public async Task RemoteSession_CurrencyOperationCrudUpdatesBothBalances()
        {
            using var sessionFactory = new HbRemoteSessionFactory(_app.Urls.First());
            using var session = sessionFactory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var balances = session.GetService<ICurrencyBalanceService>();

            Task<int> AddCurrency(string code, string currencyCode) => accounts.AddAccountAsync(new Account
            {
                Code = code, Name = currencyCode, Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = currencyCode
            });
            int byn = await AddCurrency("1.1", "BYN");
            int usd = await AddCurrency("2.1", "USD");
            int eur = await AddCurrency("2.2", "EUR");

            var exchange = new Transaction
            {
                Date = new DateTime(2026, 9, 18), DebitAccountId = byn, CreditAccountId = usd,
                Amount = 123.45m, Quantity = 37.5m, OperationKind = OperationKind.Purchase
            };
            exchange.Id = await transactions.AddTransactionAsync(exchange);
            await AssertBalances("BYN", -123.45m, "USD", 37.5m);

            exchange.Date = exchange.Date.AddMonths(1);
            exchange.DebitAccountId = usd;
            exchange.CreditAccountId = byn;
            exchange.Amount = 62.75m;
            exchange.Quantity = 20m;
            exchange.OperationKind = OperationKind.Sale;
            await transactions.UpdateTransactionAsync(exchange);
            await AssertBalances("USD", -20m, "BYN", 62.75m);

            exchange.CreditAccountId = eur;
            exchange.Amount = 18.5m;
            exchange.Quantity = 16.125m;
            exchange.OperationKind = OperationKind.Conversion;
            await transactions.UpdateTransactionAsync(exchange);
            await AssertBalances("USD", -18.5m, "EUR", 16.125m);
            var stored = Assert.Single(await transactions.GetTransactionsAsync());
            Assert.Equal((exchange.Id, exchange.Date, OperationKind.Conversion), (stored.Id, stored.Date, stored.OperationKind));

            await transactions.DeleteTransactionAsync(exchange.Id);
            Assert.Empty(await transactions.GetTransactionsAsync());
            Assert.Empty(await balances.GetBalancesAsync());

            async Task AssertBalances(string debit, decimal debitAmount, string credit, decimal creditAmount)
            {
                var totals = (await balances.GetBalancesAsync()).ToDictionary(b => b.Currency, b => b.Amount);
                Assert.Equal(2, totals.Count);
                Assert.Equal(debitAmount, totals[debit]);
                Assert.Equal(creditAmount, totals[credit]);
            }
        }

        [Fact]
        public async Task RemoteSession_DenominationUpdatesBaseBalancesAndKind()
        {
            using var sessionFactory = new HbRemoteSessionFactory(_app.Urls.First());
            using var session = sessionFactory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var balances = session.GetService<ICurrencyBalanceService>();

            int group = await accounts.AddAccountAsync(new Account { Code = "1", Name = "Base", Kind = AccountKind.Group, Domain = AccountDomain.Currency });
            int oldBase = await accounts.AddAccountAsync(new Account
            {
                Code = "1.1", Name = "Old BYR", Kind = AccountKind.Article, Domain = AccountDomain.Currency,
                CurrencyCode = "BYR", ParentAccountId = group
            });
            int newBase = await accounts.AddAccountAsync(new Account
            {
                Code = "1.2", Name = "New BYN", Kind = AccountKind.Article, Domain = AccountDomain.Currency,
                CurrencyCode = "BYN", ParentAccountId = group
            });
            var exchange = new Transaction
            {
                Date = new DateTime(2026, 9, 18), DebitAccountId = oldBase, CreditAccountId = newBase,
                Amount = 1000m, Quantity = 1m, OperationKind = OperationKind.Denomination
            };
            exchange.Id = await transactions.AddTransactionAsync(exchange);
            await AssertBalances(-1000m, 1m);
            var stored = Assert.Single(await transactions.GetTransactionsAsync());
            Assert.Equal((exchange.Id, OperationKind.Denomination, 1000m, 1m),
                (stored.Id, stored.OperationKind, stored.Amount, stored.Quantity));

            var newDate = new DateTime(2026, 10, 1);
            exchange.Date = newDate;
            exchange.Amount = 2500m;
            exchange.Quantity = 2.5m;
            await transactions.UpdateTransactionAsync(exchange);
            await AssertBalances(-2500m, 2.5m);
            stored = Assert.Single(await transactions.GetTransactionsAsync());
            Assert.Equal((newDate, OperationKind.Denomination, 2500m, 2.5m),
                (stored.Date, stored.OperationKind, stored.Amount, stored.Quantity));

            await transactions.DeleteTransactionAsync(exchange.Id);
            Assert.Empty(await transactions.GetTransactionsAsync());
            Assert.Empty(await balances.GetBalancesAsync());

            async Task AssertBalances(decimal byr, decimal byn)
            {
                var totals = (await balances.GetBalancesAsync()).ToDictionary(b => b.Currency, b => b.Amount);
                Assert.Equal(2, totals.Count);
                Assert.Equal(byr, totals["BYR"]);
                Assert.Equal(byn, totals["BYN"]);
            }
        }

        [Fact]
        public async Task RemoteSession_AccountsUpdateDeleteValidatesReferences()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            using var session = sessionFactory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();

            int groupId = await accounts.AddAccountAsync(new Account
            {
                Code = "20.1",
                Name = "Group One",
                Kind = AccountKind.Group,
                Domain = AccountDomain.Expense
            });
            int articleId = await accounts.AddAccountAsync(new Account
            {
                Code = "20.1.1",
                Name = "Article One",
                Kind = AccountKind.Article,
                Domain = AccountDomain.Expense,
                ParentAccountId = groupId
            });
            int secondArticleId = await accounts.AddAccountAsync(new Account
            {
                Code = "20.1.2",
                Name = "Article Two",
                Kind = AccountKind.Article,
                Domain = AccountDomain.Expense,
                ParentAccountId = groupId
            });
            int currencyId = await accounts.AddAccountAsync(new Account
            {
                Code = "2.1",
                Name = "Dollar",
                Kind = AccountKind.Article,
                Domain = AccountDomain.Currency,
                CurrencyCode = "USD"
            });

            var article = await accounts.GetAccountAsync(articleId);
            Assert.NotNull(article);
            article!.Name = "Article Renamed";
            await accounts.UpdateAccountAsync(article);
            Assert.Equal("Article Renamed", (await accounts.GetAccountAsync(articleId))!.Name);

            var duplicate = await accounts.GetAccountAsync(secondArticleId);
            duplicate!.Name = "Article Renamed";
            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.UpdateAccountAsync(duplicate));

            var immutable = await accounts.GetAccountAsync(articleId);
            immutable!.Code = "CHANGED";
            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.UpdateAccountAsync(immutable));

            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.DeleteAccountAsync(groupId));

            long transactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currencyId,
                CreditAccountId = articleId,
                Amount = 10m,
                Quantity = 1m
            });
            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.DeleteAccountAsync(articleId));

            var usedCurrency = await accounts.GetAccountAsync(currencyId);
            usedCurrency!.CurrencyCode = "EUR";
            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.UpdateAccountAsync(usedCurrency));

            await transactions.DeleteTransactionAsync(transactionId);

            var unusedCurrency = await accounts.GetAccountAsync(currencyId);
            unusedCurrency!.CurrencyCode = "EUR";
            await accounts.UpdateAccountAsync(unusedCurrency);
            Assert.Equal("EUR", (await accounts.GetAccountAsync(currencyId))!.CurrencyCode);

            await accounts.DeleteAccountAsync(articleId);
            await accounts.DeleteAccountAsync(secondArticleId);
            await accounts.DeleteAccountAsync(currencyId);
            await accounts.DeleteAccountAsync(groupId);
            Assert.Empty(await accounts.GetAccountsAsync());
        }

        [Fact]
        public async Task RemoteSession_MoveAndMergeExpenseArticles()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            using var session = sessionFactory.Open("admin", Password, Tablespace);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();

            int group1 = await accounts.AddAccountAsync(new Account { Code = "20.1", Name = "Group One", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int group2 = await accounts.AddAccountAsync(new Account { Code = "20.2", Name = "Group Two", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int article1 = await accounts.AddAccountAsync(new Account { Code = "20.1.1", Name = "Coffee", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group1 });
            int article2 = await accounts.AddAccountAsync(new Account { Code = "20.2.1", Name = "Tea", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group2 });
            int currency = await accounts.AddAccountAsync(new Account { Code = "2.1", Name = "Dollar", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });

            await accounts.MoveExpenseArticleAsync(article1, group2);
            var moved = await accounts.GetAccountAsync(article1);
            Assert.Equal(group2, moved!.ParentAccountId);
            Assert.Equal("20.2.2", moved.Code);

            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.MoveExpenseArticleAsync(article1, group2));
            await Assert.ThrowsAsync<HttpRequestException>(() => accounts.MergeExpenseArticlesAsync(article1, article1));

            long transactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currency,
                CreditAccountId = article1,
                Amount = 10m,
                Quantity = 1m
            });
            Assert.Equal(1, await accounts.MergeExpenseArticlesAsync(article1, article2));
            Assert.Null(await accounts.GetAccountAsync(article1));
            var merged = (await transactions.GetTransactionsAsync()).Single(t => t.Id == transactionId);
            Assert.Equal(currency, merged.DebitAccountId);
            Assert.Equal(article2, merged.CreditAccountId);

            await transactions.DeleteTransactionAsync(transactionId);
            await accounts.DeleteAccountAsync(article2);
            await accounts.DeleteAccountAsync(currency);
            await accounts.DeleteAccountAsync(group2);
            await accounts.DeleteAccountAsync(group1);
            Assert.Empty(await accounts.GetAccountsAsync());
        }

        [Fact]
        public void Open_WithWrongPassword_Throws()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            Assert.Throws<HbException>(() => sessionFactory.Open("admin", "wrong-password", Tablespace));
        }

        [Fact]
        public async Task Admin_OverHttp_CreatesResetsAndRemovesUser()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);

            var login = sessionFactory.Login("admin", Password);
            Assert.Contains("root", login.Roles);

            var admin = (IHbAdminService)sessionFactory.GetSystemService(typeof(IHbAdminService));

            var before = (await admin.GetUsersAsync()).Count;
            var user = await admin.CreateUserAsync("testuser", "testpass");
            Assert.True(user.Id > 0);
            Assert.Equal(before + 1, (await admin.GetUsersAsync()).Count);

            await admin.ResetPasswordAsync(user.Id, "newpass");
            await admin.RemoveSubjectAsync(user.Id);
            Assert.Equal(before, (await admin.GetUsersAsync()).Count);
        }

        [Fact]
        public async Task Admin_OverHttp_DeletesTablespace()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            sessionFactory.Login("admin", Password);
            var admin = (IHbAdminService)sessionFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_del_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var catalog = "HB_" + name;
            var created = await admin.CreateTablespaceAsync(name);
            try
            {
                Assert.True(DatabaseExists(catalog));

                await admin.DeleteTablespaceAsync(created.Id);

                Assert.DoesNotContain(await admin.GetTablespacesAsync(), t => t.Id == created.Id);
                Assert.False(DatabaseExists(catalog));
                await admin.DeleteTablespaceAsync(created.Id);
            }
            finally
            {
                DropDatabase(catalog);
            }
        }

        [Fact]
        public async Task Admin_OverHttp_GrantsAndRevokesAcl()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            sessionFactory.Login("admin", Password);
            var admin = (IHbAdminService)sessionFactory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == Tablespace);
            var user = await admin.CreateUserAsync("http_reader", "reader123");
            try
            {
                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.DoesNotContain(Tablespace, readerFactory.Login(user.Name, "reader123").Tablespaces);
                    using var session = readerFactory.Open(user.Name, "reader123", Tablespace);
                    await Assert.ThrowsAsync<HttpRequestException>(() => session.GetService<IAccountsService>().GetAccountsAsync());
                }

                var granted = await admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.True(granted.Id > 0);
                Assert.Single(await admin.GetAclAsync(), a => a.SubjectId == user.Id && a.ObjectId == tablespace.Id);

                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.Contains(Tablespace, readerFactory.Login(user.Name, "reader123").Tablespaces);
                    using var session = readerFactory.Open(user.Name, "reader123", Tablespace);
                    Assert.Empty(await session.GetService<IAccountsService>().GetAccountsAsync());
                }

                await admin.RevokeAclAsync(granted.Id);
                Assert.DoesNotContain(await admin.GetAclAsync(), a => a.SubjectId == user.Id);
                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.DoesNotContain(Tablespace, readerFactory.Login(user.Name, "reader123").Tablespaces);
                    using var session = readerFactory.Open(user.Name, "reader123", Tablespace);
                    await Assert.ThrowsAsync<HttpRequestException>(() => session.GetService<IAccountsService>().GetAccountsAsync());
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Admin_OverHttp_ManagesMemberships()
        {
            var baseUrl = _app.Urls.First();
            using var sessionFactory = new HbRemoteSessionFactory(baseUrl);
            sessionFactory.Login("admin", Password);
            var admin = (IHbAdminService)sessionFactory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == Tablespace);
            var user = await admin.CreateUserAsync("http_member", "member123");
            var group = await admin.CreateGroupAsync("http_members_group");
            try
            {
                await admin.GrantAclAsync(group.Id, tablespace.Id, (int)AclPermission.Use);
                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.DoesNotContain(Tablespace, readerFactory.Login(user.Name, "member123").Tablespaces);
                }

                var added = await admin.AddMembershipAsync(group.Id, user.Id);
                Assert.True(added.Id > 0);
                Assert.Equal((group.Id, user.Id), (added.GroupId, added.SubjectId));
                var again = await admin.AddMembershipAsync(group.Id, user.Id);
                Assert.Equal(added.Id, again.Id);
                Assert.Single(await admin.GetMembershipsAsync(), m => m.GroupId == group.Id && m.SubjectId == user.Id);

                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.Contains(Tablespace, readerFactory.Login(user.Name, "member123").Tablespaces);
                    using var session = readerFactory.Open(user.Name, "member123", Tablespace);
                    Assert.Empty(await session.GetService<IAccountsService>().GetAccountsAsync());
                }

                await admin.RemoveMembershipAsync(added.Id);
                Assert.DoesNotContain(await admin.GetMembershipsAsync(), m => m.GroupId == group.Id && m.SubjectId == user.Id);
                using (var readerFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.DoesNotContain(Tablespace, readerFactory.Login(user.Name, "member123").Tablespaces);
                }

                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                using var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { user = "admin", password = Password });
                loginResponse.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
                var token = document.RootElement.GetProperty("token").GetString();
                using var invalidRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/memberships")
                {
                    Content = JsonContent.Create(new { groupId = user.Id, subjectId = group.Id })
                };
                invalidRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var invalidResponse = await client.SendAsync(invalidRequest);
                Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                await admin.RemoveSubjectAsync(group.Id);
            }
        }

        [Fact]
        public async Task Admin_AclEndpoints_RequireRoot()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == Tablespace);
            var user = await admin.CreateUserAsync("http_nonroot", "nonroot123");
            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                using var anonymous = await client.PostAsJsonAsync("/api/admin/acl", new { subjectId = user.Id, objectId = tablespace.Id, permissions = 1 });
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

                using var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { user = user.Name, password = "nonroot123" });
                loginResponse.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
                var token = document.RootElement.GetProperty("token").GetString();
                Assert.False(string.IsNullOrEmpty(token));

                using var grantRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/acl")
                {
                    Content = JsonContent.Create(new { subjectId = user.Id, objectId = tablespace.Id, permissions = 1 })
                };
                grantRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var grantResponse = await client.SendAsync(grantRequest);
                Assert.Equal(HttpStatusCode.Forbidden, grantResponse.StatusCode);

                using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/admin/acl/1");
                deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var deleteResponse = await client.SendAsync(deleteRequest);
                Assert.Equal(HttpStatusCode.Forbidden, deleteResponse.StatusCode);

                using var anonymousTablespaceDelete = new HttpRequestMessage(HttpMethod.Delete, "/api/admin/tablespaces/1");
                using var anonymousTablespaceDeleteResponse = await client.SendAsync(anonymousTablespaceDelete);
                Assert.Equal(HttpStatusCode.Unauthorized, anonymousTablespaceDeleteResponse.StatusCode);

                using var tablespaceDeleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/admin/tablespaces/1");
                tablespaceDeleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var tablespaceDeleteResponse = await client.SendAsync(tablespaceDeleteRequest);
                Assert.Equal(HttpStatusCode.Forbidden, tablespaceDeleteResponse.StatusCode);

                using var anonymousMembership = await client.PostAsJsonAsync("/api/admin/memberships", new { groupId = user.Id, subjectId = tablespace.Id });
                Assert.Equal(HttpStatusCode.Unauthorized, anonymousMembership.StatusCode);

                using var addMembershipRequest = new HttpRequestMessage(HttpMethod.Post, "/api/admin/memberships")
                {
                    Content = JsonContent.Create(new { groupId = user.Id, subjectId = tablespace.Id })
                };
                addMembershipRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var addMembershipResponse = await client.SendAsync(addMembershipRequest);
                Assert.Equal(HttpStatusCode.Forbidden, addMembershipResponse.StatusCode);

                using var removeMembershipRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/admin/memberships/1");
                removeMembershipRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var removeMembershipResponse = await client.SendAsync(removeMembershipRequest);
                Assert.Equal(HttpStatusCode.Forbidden, removeMembershipResponse.StatusCode);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Auth_ChangePassword_OverHttp()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_chpwd_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            try
            {
                using (var userFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    userFactory.Login(name, "old-pass");
                    var auth = (IAuthenticationService)userFactory.GetSystemService(typeof(IAuthenticationService));
                    await auth.ChangePasswordAsync(name, "old-pass", "new-pass");

                    var error = await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(name, "wrong-pass", "other-pass"));
                    Assert.Equal("Неверный текущий пароль.", error.Message);
                }

                using (var oldFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    Assert.Throws<HbException>(() => oldFactory.Login(name, "old-pass"));
                }

                using (var newFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    var login = newFactory.Login(name, "new-pass");
                    Assert.NotNull(login);
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Auth_ChangePassword_RequiresAuthentication()
        {
            using var client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            using var response = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "old-pass", newPassword = "new-pass" });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task RemoteAuthentication_RejectsOtherUserName()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_chpwd_other_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            try
            {
                var auth = (IAuthenticationService)adminFactory.GetSystemService(typeof(IAuthenticationService));
                var error = await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(name, "old-pass", "new-pass"));
                Assert.Equal("Можно изменить пароль только текущего пользователя.", error.Message);

                using (var checkFactory = new HbRemoteSessionFactory(baseUrl))
                {
                    var login = checkFactory.Login(name, "old-pass");
                    Assert.NotNull(login);
                }

                using (var adminCheck = new HbRemoteSessionFactory(baseUrl))
                {
                    var login = adminCheck.Login("admin", Password);
                    Assert.NotNull(login);
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task TablespaceHeader_IsValidatedWithProperStatusCodes()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_header_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "header123");
            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                var (adminToken, _) = await LoginRawAsync(client, "admin", Password);

                using (var missing = await SendAsync(client, HttpMethod.Get, "/api/accounts", adminToken, null))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
                }

                using (var forbidden = await SendAsync(client, HttpMethod.Get, "/api/accounts", adminToken, "no_such_tablespace"))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                }

                using (var ok = await SendAsync(client, HttpMethod.Get, "/api/accounts", adminToken, Tablespace))
                {
                    Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
                }

                var (userToken, _) = await LoginRawAsync(client, name, "header123");
                using var denied = await SendAsync(client, HttpMethod.Get, "/api/accounts", userToken, Tablespace);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task RefreshToken_RenewsAccessAndIsNotAcceptedAsAccess()
        {
            using var client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            var (token, refreshToken) = await LoginRawAsync(client, "admin", Password);
            Assert.False(string.IsNullOrWhiteSpace(refreshToken));

            using (var asAccess = await SendAsync(client, HttpMethod.Get, "/api/accounts", refreshToken, Tablespace))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, asAccess.StatusCode);
            }

            using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
            {
                Content = JsonContent.Create(new { refreshToken })
            };
            using var refreshResponse = await client.SendAsync(refreshRequest);
            Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
            using var document = JsonDocument.Parse(await refreshResponse.Content.ReadAsStringAsync());
            var renewed = document.RootElement.GetProperty("token").GetString();
            var renewedRefresh = document.RootElement.GetProperty("refreshToken").GetString();
            Assert.False(string.IsNullOrWhiteSpace(renewed));
            Assert.False(string.IsNullOrWhiteSpace(renewedRefresh));

            using var ok = await SendAsync(client, HttpMethod.Get, "/api/accounts", renewed!, Tablespace);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        [Fact]
        public async Task ExpiredAccessToken_IsRejectedAndClientRefreshesIt()
        {
            var shortApp = Program.BuildApp(new[]
            {
                "SystemConnectionString=" + SystemCs,
                "Jwt:Key=" + JwtKey,
                "Jwt:AccessTokenLifetime=00:00:02",
                "Jwt:ClockSkew=00:00:00"
            });
            shortApp.Urls.Add("http://127.0.0.1:0");
            await shortApp.StartAsync();
            try
            {
                var baseUrl = shortApp.Urls.First();
                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                var (token, refreshToken) = await LoginRawAsync(client, "admin", Password);
                await Task.Delay(2500);

                using (var expired = await SendAsync(client, HttpMethod.Get, "/api/accounts", token, Tablespace))
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
                }

                using (var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
                {
                    Content = JsonContent.Create(new { refreshToken })
                })
                using (var refreshResponse = await client.SendAsync(refreshRequest))
                {
                    Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
                }

                using var factory = new HbRemoteSessionFactory(baseUrl);
                using var session = factory.Open("admin", Password, Tablespace);
                Assert.NotNull(await session.GetService<IAccountsService>().GetAccountsAsync());
                await Task.Delay(2500);
                Assert.NotNull(await session.GetService<IAccountsService>().GetAccountsAsync());
            }
            finally
            {
                await shortApp.StopAsync();
                ((IDisposable)shortApp).Dispose();
            }
        }

        [Fact]
        public async Task PasswordChange_InvalidatesExistingTokensAndIssuesNewPair()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == Tablespace);
            var name = "http_pwd_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            await admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use);
            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                var (oldToken, oldRefresh) = await LoginRawAsync(client, name, "old-pass");
                using (var ok = await SendAsync(client, HttpMethod.Get, "/api/accounts", oldToken, Tablespace))
                {
                    Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
                }

                using var changeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
                {
                    Content = JsonContent.Create(new { currentPassword = "old-pass", newPassword = "new-pass" })
                };
                changeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
                using var changeResponse = await client.SendAsync(changeRequest);
                Assert.Equal(HttpStatusCode.OK, changeResponse.StatusCode);
                using var changed = JsonDocument.Parse(await changeResponse.Content.ReadAsStringAsync());
                var newToken = changed.RootElement.GetProperty("token").GetString()!;

                using (var oldAccess = await SendAsync(client, HttpMethod.Get, "/api/accounts", oldToken, Tablespace))
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, oldAccess.StatusCode);
                }

                using var oldRefreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
                {
                    Content = JsonContent.Create(new { refreshToken = oldRefresh })
                };
                using var oldRefreshResponse = await client.SendAsync(oldRefreshRequest);
                Assert.Equal(HttpStatusCode.Unauthorized, oldRefreshResponse.StatusCode);

                using var newAccess = await SendAsync(client, HttpMethod.Get, "/api/accounts", newToken, Tablespace);
                Assert.Equal(HttpStatusCode.OK, newAccess.StatusCode);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task RoleChanges_ApplyToExistingTokenWithoutRelogin()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var rootGroup = Assert.Single(await admin.GetGroupsAsync(), g => g.Name == "root");
            var name = "http_role_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "role123");
            var membership = await admin.AddMembershipAsync(rootGroup.Id, user.Id);
            try
            {
                using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
                var (token, _) = await LoginRawAsync(client, name, "role123");
                using (var before = await SendAsync(client, HttpMethod.Get, "/api/admin/users", token, null))
                {
                    Assert.Equal(HttpStatusCode.OK, before.StatusCode);
                }

                await admin.RemoveMembershipAsync(membership.Id);
                using var after = await SendAsync(client, HttpMethod.Get, "/api/admin/users", token, null);
                Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task RemovedUser_TokenIsRejected()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_removed_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "remove123");
            using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
            var (token, _) = await LoginRawAsync(client, name, "remove123");

            await admin.RemoveSubjectAsync(user.Id);

            using var changeRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
            {
                Content = JsonContent.Create(new { currentPassword = "remove123", newPassword = "other123" })
            };
            changeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(changeRequest);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public void BuildApp_RejectsMissingOrShortJwtKey()
        {
            Assert.Throws<InvalidOperationException>(() =>
                Program.BuildApp(new[] { "SystemConnectionString=" + SystemCs, "Jwt:Key=" }));
            Assert.Throws<InvalidOperationException>(() =>
                Program.BuildApp(new[] { "SystemConnectionString=" + SystemCs, "Jwt:Key=too-short" }));
        }

        private static async Task<(string Token, string RefreshToken)> LoginRawAsync(HttpClient client, string userName, string password)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/login", new { user = userName, password });
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (
                document.RootElement.GetProperty("token").GetString()!,
                document.RootElement.GetProperty("refreshToken").GetString()!);
        }

        private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, string token, string? tablespace)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (tablespace is not null)
            {
                request.Headers.Add("X-Hb-Tablespace", tablespace);
            }

            return client.SendAsync(request);
        }

        private static void Seed()
        {
            var system = new SystemDbInitializer(Master, SystemDb, Path.Combine(DataDir, SystemDb + ".mdf"), Path.Combine(DataDir, SystemDb + "_log.ldf"));
            system.Initialize();
            system.SeedAdmin("admin", Password);
            system.SeedTablespace(Tablespace, TenantCs);

            var tenant = new DbMigrator(Master, TenantDb, Path.Combine(DataDir, TenantDb + ".mdf"), Path.Combine(DataDir, TenantDb + "_log.ldf"));
            tenant.Migrate();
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

        private static bool DatabaseExists(string databaseName)
        {
            using var connection = new SqlConnection(Master);
            connection.Open();
            using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
            command.Parameters.AddWithValue("@name", databaseName);
            var result = command.ExecuteScalar();
            return result is not null && result != DBNull.Value;
        }

        private static void DropDatabase(string databaseName)
        {
            using var connection = new SqlConnection(Master);
            connection.Open();

            var sql = "IF DB_ID(N'" + databaseName + "') IS NOT NULL " +
                      "BEGIN ALTER DATABASE [" + databaseName + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                      "DROP DATABASE [" + databaseName + "]; END";

            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void CleanupFiles()
        {
            foreach (var path in new[]
            {
                Path.Combine(DataDir, SystemDb + ".mdf"), Path.Combine(DataDir, SystemDb + "_log.ldf"),
                Path.Combine(DataDir, TenantDb + ".mdf"), Path.Combine(DataDir, TenantDb + "_log.ldf")
            })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
