using System.Diagnostics;
using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using HB.Domain;
using HB.Infrastructure.Data.Migration;
using Microsoft.Data.SqlClient;
using Xunit;

namespace HB.Bootstrap.Tests
{
    public sealed partial class BootstrapIntegrationTests : IAsyncLifetime
    {
        private const string MasterConnectionString = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
        private const string DatabaseName = "HB_Test_Bootstrap";
        private const string SystemDatabaseName = "HB_System_Test";
        private const string DataDirectory = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-test";
        private const string AdminPassword = "AdminPass123!";

        private static readonly string TenantConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=" + DatabaseName + ";Integrated Security=true;TrustServerCertificate=true";
        private static readonly string SystemConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=" + SystemDatabaseName + ";Integrated Security=true;TrustServerCertificate=true";

        private readonly string _dataFilePath = Path.Combine(DataDirectory, DatabaseName + ".mdf");
        private readonly string _logFilePath = Path.Combine(DataDirectory, DatabaseName + "_log.ldf");
        private readonly string _systemDataFilePath = Path.Combine(DataDirectory, SystemDatabaseName + ".mdf");
        private readonly string _systemLogFilePath = Path.Combine(DataDirectory, SystemDatabaseName + "_log.ldf");

        public Task InitializeAsync()
        {
            EnsureLocalDb();

            new DbMigrator(MasterConnectionString, DatabaseName, _dataFilePath, _logFilePath).Migrate();

            var system = new SystemDbInitializer(MasterConnectionString, SystemDatabaseName, _systemDataFilePath, _systemLogFilePath);
            system.Initialize();
            system.SeedAdmin("admin", AdminPassword);
            system.SeedTablespace(DatabaseName, TenantConnectionString);

            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            DropDatabase(DatabaseName);
            DropDatabase(SystemDatabaseName);
            CleanupFiles();
            return Task.CompletedTask;
        }

        [Fact]
        public void Open_WithWrongPassword_Throws()
        {
            using var sessionFactory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            Assert.Throws<HbException>(() => sessionFactory.Open("admin", "wrong-password", DatabaseName));
        }

        [Fact]
        public async Task Open_Authenticates_ResolvesServices_And_RoundTrips()
        {
            using var sessionFactory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = sessionFactory.Open("admin", AdminPassword, DatabaseName);

            var accountsService = session.GetService<IAccountsService>();
            var transactionsService = session.GetService<ITransactionsService>();
            var permissionService = session.GetService<IPermissionService>();

            Assert.True(permissionService.IsAllowed("root"));

            var groupId = await accountsService.AddAccountAsync(new Account
            {
                Code = "G1",
                Name = "Group One",
                Description = "group",
                Kind = AccountKind.Group
            });

            var articleId = await accountsService.AddAccountAsync(new Account
            {
                Code = "A1",
                Name = "Article One",
                Description = "article",
                Kind = AccountKind.Article
            });

            Assert.True(groupId > 0);
            Assert.True(articleId > 0);

            var transactionId = await transactionsService.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18, 12, 0, 0),
                DebitAccountId = groupId,
                CreditAccountId = articleId,
                Amount = 123.4567m,
                Quantity = 2.5m,
                Comment = "auth transaction"
            });

            Assert.True(transactionId > 0);

            var accounts = await accountsService.GetAccountsAsync();
            Assert.Equal(2, accounts.Count);
        }

        [Fact]
        public async Task Reports_ReturnTreeData()
        {
            using var sessionFactory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = sessionFactory.Open("admin", AdminPassword, DatabaseName);

            var accountsService = session.GetService<IAccountsService>();
            var transactionsService = session.GetService<ITransactionsService>();

            int cashId = await accountsService.AddAccountAsync(new Account { Code = "CASH", Name = "Cash", Domain = AccountDomain.Currency });
            int groupId = await accountsService.AddAccountAsync(new Account { Code = "20.1", Name = "Daily", Domain = AccountDomain.Expense, Kind = AccountKind.Group });
            int foodId = await accountsService.AddAccountAsync(new Account { Code = "20.1.1", Name = "Food / drink", Domain = AccountDomain.Expense, ParentAccountId = groupId });

            await transactionsService.AddTransactionAsync(new Transaction { Date = new DateTime(2026, 1, 15), DebitAccountId = cashId, CreditAccountId = foodId, Amount = 100m, Quantity = 1m });
            await transactionsService.AddTransactionAsync(new Transaction { Date = new DateTime(2026, 2, 20), DebitAccountId = cashId, CreditAccountId = foodId, Amount = 50m, Quantity = 1m });

            var reportProvider = session.GetService<IHbReportProvider>();
            using (var reporter = reportProvider.GetReporter(null, null))
            {
                var sections = reporter.GetReportNodes(null);
                Assert.Equal(5, sections.Count);
                var expenses = sections.Single(n => n.Name == "Расходы");
                Assert.Null(expenses.Sum);
                var cash = Assert.Single(reporter.GetReportNodes(expenses.Path));
                Assert.Equal(150m, cash.Sum);
                Assert.True(cash.HasChildren);
                var group = Assert.Single(reporter.GetReportNodes(cash.Path));
                Assert.Equal("Daily", group.Name);
                var article = Assert.Single(reporter.GetReportNodes(group.Path));
                Assert.Equal("Food / drink", article.Name);
                var dates = reporter.GetReportNodes(article.Path);
                Assert.Equal(2, dates.Count);
                Assert.Equal(100m, dates.Single(d => d.Name == "2026-01-15").Sum);
                Assert.Equal(50m, dates.Single(d => d.Name == "2026-02-20").Sum);
                Assert.All(dates, d => { Assert.False(d.HasChildren); Assert.Empty(reporter.GetReportNodes(d.Path)); });
            }

        }

        [Fact]
        public async Task LocalOlap_MatchesLegacyReports()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            await HB.Tests.OlapRegression.VerifyAsync(session);
        }

        [Fact]
        public async Task Reports_SeparatePeriodMovementsFromClosingBalances()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            Task<int> Add(string code, AccountDomain domain) => accounts.AddAccountAsync(new Account { Code = code, Name = code, Domain = domain });
            int cash = await Add("cash", AccountDomain.Currency), foreign = await Add("usd", AccountDomain.Currency), euro = await Add("eur", AccountDomain.Currency);
            int deposit = await Add("deposit", AccountDomain.Deposit), party = await Add("party", AccountDomain.Liability), profit = await Add("salary", AccountDomain.Profit);
            int other = await Add("other", AccountDomain.Liability);
            int baseGroup = await accounts.AddAccountAsync(new Account { Code = "1", Name = "Base", Kind = AccountKind.Group, Domain = AccountDomain.Currency });
            int oldBase = await accounts.AddAccountAsync(new Account { Code = "1.1", Name = "Old base", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYR", ParentAccountId = baseGroup });
            int newBase = await accounts.AddAccountAsync(new Account { Code = "1.2", Name = "New base", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN", ParentAccountId = baseGroup });
            var date = new DateTime(2026, 1, 15, 20, 0, 0);
            Task Post(int debit, int credit, decimal amount, OperationKind kind, int offset = 0, decimal quantity = 1) =>
                transactions.AddTransactionAsync(new Transaction { Date = date.AddDays(offset), DebitAccountId = debit, CreditAccountId = credit,
                    Amount = amount, Quantity = quantity, OperationKind = kind });
            await Post(cash, deposit, 100, OperationKind.DepositTopUp, -1);
            await Post(cash, deposit, 5, OperationKind.DepositInterest);
            await Post(cash, deposit, 10, OperationKind.DepositTopUp);
            await Post(deposit, cash, 20, OperationKind.DepositWithdrawal);
            await Post(deposit, cash, 90, OperationKind.DepositWithdrawal, 1);
            await Post(cash, party, 30, OperationKind.Receivable, -1);
            await Post(party, cash, 6, OperationKind.ReceivableRepayment);
            await Post(other, cash, 24, OperationKind.ReceivableRepayment);
            await Post(party, cash, 17, OperationKind.Payable);
            await Post(cash, party, 17, OperationKind.PayableRepayment);
            await Post(profit, cash, 60, OperationKind.None);
            await Post(cash, foreign, 300, OperationKind.Purchase, quantity: 3);
            await Post(foreign, cash, 220, OperationKind.Sale, quantity: 2);
            await Post(foreign, euro, 4, OperationKind.Conversion, quantity: 3.5m);
            await Post(oldBase, newBase, 1000, OperationKind.Denomination, quantity: 1);

            using var report = session.GetService<IHbReportProvider>().GetReporter(date.Date, date.Date);
            ReportNodeDto Only(string path) => Assert.Single(report.GetReportNodes(path));
            Assert.Equal(60, Only("profits").Sum);
            Assert.Equal(10, Only("deposits/inc").Sum);
            Assert.Equal(20, Only("deposits/dec").Sum);
            Assert.Equal(-10, Only("deposits/balance").Sum);
            Assert.Equal(5, Only("deposits/percent").Sum);
            var closing = Only(Only("deposits/remainder").Path);
            Assert.Equal(95, closing.Sum);
            Assert.False(closing.HasChildren);
            Assert.Equal(30, Only("liabilities/receivable-repayment").Sum);
            var debts = Only("liabilities/remainder/receivable");
            Assert.Equal(0, debts.Sum);
            Assert.Equal(24, report.GetReportNodes(debts.Path).Single(n => n.Name == "party").Sum);
            Assert.Equal(-24, report.GetReportNodes(debts.Path).Single(n => n.Name == "other").Sum);
            Assert.Empty(report.GetReportNodes("liabilities/remainder/payable"));
            Assert.Equal(6, Only("currency/sell").Sum);
            var bought = report.GetReportNodes("currency/buy");
            Assert.Equal(3, bought.Single(n => n.Name == "usd").Sum);
            Assert.Equal(3.5m, bought.Single(n => n.Name == "eur").Sum);
            Assert.DoesNotContain(bought, n => n.Name is "BYR" or "BYN");
            Assert.DoesNotContain(report.GetReportNodes("currency/sell"), n => n.Name is "BYR" or "BYN");
            var sent = Assert.Single(report.GetReportNodes("currency/denomination/out"));
            Assert.Equal(("BYR", 1000m), (sent.Name, sent.Sum));
            var sentDay = Assert.Single(report.GetReportNodes(sent.Path));
            Assert.Equal(("2026-01-15", 1000m), (sentDay.Name, sentDay.Sum));
            var received = Assert.Single(report.GetReportNodes("currency/denomination/in"));
            Assert.Equal(("BYN", 1m), (received.Name, received.Sum));
            var receivedDay = Assert.Single(report.GetReportNodes(received.Path));
            Assert.Equal(("2026-01-15", 1m), (receivedDay.Name, receivedDay.Sum));
            var totals = (await session.GetService<ICurrencyBalanceService>().GetBalancesAsync()).ToDictionary(b => b.Currency, b => b.Amount);
            Assert.Equal(2, totals.Count);
            Assert.Equal(-1000m, totals["BYR"]);
            Assert.Equal(1m, totals["BYN"]);
            Assert.Empty(report.GetReportNodes("unknown/path"));
        }

        [Fact]
        public async Task Reports_TreatPeriodBoundsAsInclusiveCalendarDates()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            int cash = await accounts.AddAccountAsync(new Account { Code = "CASH", Name = "Cash", Domain = AccountDomain.Currency });
            int group = await accounts.AddAccountAsync(new Account { Code = "20.1", Name = "Daily", Domain = AccountDomain.Expense, Kind = AccountKind.Group });
            int food = await accounts.AddAccountAsync(new Account { Code = "20.1.1", Name = "Food", Domain = AccountDomain.Expense, ParentAccountId = group });
            await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 1, 15), DebitAccountId = cash, CreditAccountId = food, Amount = 100m, Quantity = 1m
            });
            await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 1, 16), DebitAccountId = cash, CreditAccountId = food, Amount = 50m, Quantity = 1m
            });

            using (var report = session.GetService<IHbReportProvider>().GetReporter(
                new DateTime(2026, 1, 15, 21, 0, 0), new DateTime(2026, 1, 15, 23, 30, 0)))
            {
                var expenses = Assert.Single(report.GetReportNodes(null), n => n.Path == "expenses");
                var currency = Assert.Single(report.GetReportNodes(expenses.Path));
                Assert.Equal(100m, currency.Sum);
            }

            Assert.Throws<ArgumentException>(() => session.GetService<IHbReportProvider>().GetReporter(
                new DateTime(2026, 1, 16), new DateTime(2026, 1, 15)));
        }

        [Fact]
        public async Task Admin_AclGrantRevoke_ControlsUserTablespaceAccess()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var reader = await admin.CreateUserAsync("acl_reader", "reader-pass");
            try
            {
                Assert.Empty(factory.Login(reader.Name, "reader-pass").Tablespaces);
                Assert.Throws<HbTablespaceAccessException>(() => factory.Open(reader.Name, "reader-pass", DatabaseName));

                var granted = await admin.GrantAclAsync(reader.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.True(granted.Id > 0);
                Assert.Equal((reader.Id, tablespace.Id, (int)AclPermission.Use), (granted.SubjectId, granted.ObjectId, granted.Permissions));
                Assert.Contains(DatabaseName, factory.Login(reader.Name, "reader-pass").Tablespaces);
                using (var session = factory.Open(reader.Name, "reader-pass", DatabaseName))
                {
                    Assert.NotNull(session);
                }

                var again = await admin.GrantAclAsync(reader.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.Equal(granted.Id, again.Id);
                Assert.Single(await admin.GetAclAsync(), a => a.SubjectId == reader.Id && a.ObjectId == tablespace.Id);

                await admin.RevokeAclAsync(granted.Id);
                Assert.Empty(factory.Login(reader.Name, "reader-pass").Tablespaces);
                Assert.Throws<HbTablespaceAccessException>(() => factory.Open(reader.Name, "reader-pass", DatabaseName));
                Assert.DoesNotContain(await admin.GetAclAsync(), a => a.SubjectId == reader.Id);
            }
            finally
            {
                await admin.RemoveSubjectAsync(reader.Id);
            }
        }

        [Fact]
        public async Task Admin_AclGroupGrant_AppliesThroughTransitiveMembership()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var user = await admin.CreateUserAsync("acl_group_user", "group-pass");
            var inner = await admin.CreateGroupAsync("acl_inner");
            var outer = await admin.CreateGroupAsync("acl_outer");
            try
            {
                await admin.AddMembershipAsync(inner.Id, user.Id);
                await admin.AddMembershipAsync(outer.Id, inner.Id);
                Assert.Empty(factory.Login(user.Name, "group-pass").Tablespaces);

                var granted = await admin.GrantAclAsync(outer.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.Contains(DatabaseName, factory.Login(user.Name, "group-pass").Tablespaces);
                using (factory.Open(user.Name, "group-pass", DatabaseName))
                {
                }

                await admin.RevokeAclAsync(granted.Id);
                Assert.Empty(factory.Login(user.Name, "group-pass").Tablespaces);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                await admin.RemoveSubjectAsync(outer.Id);
                await admin.RemoveSubjectAsync(inner.Id);
            }
        }

        [Fact]
        public async Task Admin_Membership_ControlsGroupAccessAndIsIdempotent()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var user = await admin.CreateUserAsync("membership_reader", "membership-pass");
            var group = await admin.CreateGroupAsync("membership_group");
            try
            {
                await admin.GrantAclAsync(group.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.Empty(factory.Login(user.Name, "membership-pass").Tablespaces);
                Assert.Throws<HbTablespaceAccessException>(() => factory.Open(user.Name, "membership-pass", DatabaseName));

                var added = await admin.AddMembershipAsync(group.Id, user.Id);
                Assert.True(added.Id > 0);
                Assert.Equal((group.Id, user.Id), (added.GroupId, added.SubjectId));
                var again = await admin.AddMembershipAsync(group.Id, user.Id);
                Assert.Equal(added.Id, again.Id);
                Assert.Single(await admin.GetMembershipsAsync(), m => m.GroupId == group.Id && m.SubjectId == user.Id);

                Assert.Contains(DatabaseName, factory.Login(user.Name, "membership-pass").Tablespaces);
                using (factory.Open(user.Name, "membership-pass", DatabaseName))
                {
                }

                await admin.RemoveMembershipAsync(added.Id);
                Assert.DoesNotContain(await admin.GetMembershipsAsync(), m => m.GroupId == group.Id && m.SubjectId == user.Id);
                Assert.Empty(factory.Login(user.Name, "membership-pass").Tablespaces);
                Assert.Throws<HbTablespaceAccessException>(() => factory.Open(user.Name, "membership-pass", DatabaseName));

                await admin.RemoveMembershipAsync(added.Id);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                await admin.RemoveSubjectAsync(group.Id);
            }
        }

        [Fact]
        public async Task Admin_Membership_RejectsInvalidSubjectsAndCycles()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var user = await admin.CreateUserAsync("membership_invalid_user", "invalid-pass");
            var groupA = await admin.CreateGroupAsync("membership_cycle_a");
            var groupB = await admin.CreateGroupAsync("membership_cycle_b");
            try
            {
                await Assert.ThrowsAsync<HbException>(() => admin.AddMembershipAsync(999999, user.Id));
                await Assert.ThrowsAsync<HbException>(() => admin.AddMembershipAsync(user.Id, groupA.Id));
                await Assert.ThrowsAsync<HbException>(() => admin.AddMembershipAsync(groupA.Id, 999999));
                await Assert.ThrowsAsync<HbException>(() => admin.AddMembershipAsync(groupA.Id, groupA.Id));

                await admin.AddMembershipAsync(groupA.Id, groupB.Id);
                await Assert.ThrowsAsync<HbException>(() => admin.AddMembershipAsync(groupB.Id, groupA.Id));

                var unrelated = await admin.CreateGroupAsync("membership_cycle_c");
                try
                {
                    var added = await admin.AddMembershipAsync(unrelated.Id, groupA.Id);
                    Assert.Equal((unrelated.Id, groupA.Id), (added.GroupId, added.SubjectId));
                }
                finally
                {
                    await admin.RemoveSubjectAsync(unrelated.Id);
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                await admin.RemoveSubjectAsync(groupA.Id);
                await admin.RemoveSubjectAsync(groupB.Id);
            }
        }

        [Fact]
        public async Task Admin_RemoveSubject_CleansUpMemberships()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var user = await admin.CreateUserAsync("membership_cleanup_user", "cleanup-pass");
            var group = await admin.CreateGroupAsync("membership_cleanup_group");
            var other = await admin.CreateUserAsync("membership_cleanup_other", "cleanup-pass");
            try
            {
                await admin.AddMembershipAsync(group.Id, user.Id);
                await admin.AddMembershipAsync(group.Id, other.Id);

                await admin.RemoveSubjectAsync(user.Id);
                Assert.DoesNotContain(await admin.GetMembershipsAsync(), m => m.SubjectId == user.Id);

                await admin.RemoveSubjectAsync(group.Id);
                Assert.DoesNotContain(await admin.GetMembershipsAsync(), m => m.GroupId == group.Id);
            }
            finally
            {
                await admin.RemoveSubjectAsync(other.Id);
            }
        }

        [Fact]
        public async Task Admin_RemoveSubject_CleansUpAcl()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var user = await admin.CreateUserAsync("acl_remove_user", "remove-pass");
            var group = await admin.CreateGroupAsync("acl_remove_group");
            await admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use);
            await admin.GrantAclAsync(group.Id, tablespace.Id, (int)AclPermission.Use);

            await admin.RemoveSubjectAsync(user.Id);
            await admin.RemoveSubjectAsync(group.Id);

            var acl = await admin.GetAclAsync();
            Assert.DoesNotContain(acl, a => a.SubjectId == user.Id || a.SubjectId == group.Id);
            Assert.DoesNotContain(await admin.GetUsersAsync(), u => u.Id == user.Id);
            Assert.DoesNotContain(await admin.GetGroupsAsync(), g => g.Id == group.Id);
        }

        [Fact]
        public async Task Admin_AclValidation_RejectsInvalidIdsAndUpdatesZeroPermissionRow()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var user = await admin.CreateUserAsync("acl_validation", "validation-pass");
            try
            {
                await Assert.ThrowsAsync<HbException>(() => admin.GrantAclAsync(999999, tablespace.Id, 1));
                await Assert.ThrowsAsync<HbException>(() => admin.GrantAclAsync(user.Id, 999999, 1));
                await Assert.ThrowsAsync<HbException>(() => admin.GrantAclAsync(user.Id, tablespace.Id, 0));
                await Assert.ThrowsAsync<HbException>(() => admin.GrantAclAsync(user.Id, tablespace.Id, -1));

                InsertAclRow(user.Id, tablespace.Id, 0);
                var zeroRow = Assert.Single(await admin.GetAclAsync(), a => a.SubjectId == user.Id && a.ObjectId == tablespace.Id);
                Assert.Equal(0, zeroRow.Permissions);
                Assert.Empty(factory.Login(user.Name, "validation-pass").Tablespaces);

                var granted = await admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use);
                Assert.Equal(zeroRow.Id, granted.Id);
                Assert.Equal((int)AclPermission.Use, granted.Permissions);
                Assert.Single(await admin.GetAclAsync(), a => a.SubjectId == user.Id && a.ObjectId == tablespace.Id);
                Assert.Contains(DatabaseName, factory.Login(user.Name, "validation-pass").Tablespaces);

                await admin.RevokeAclAsync(granted.Id);
                InsertAclRow(user.Id, tablespace.Id, -1);
                Assert.Contains(DatabaseName, factory.Login(user.Name, "validation-pass").Tablespaces);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task SessionScopedAdminService_RequiresRootRole()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var tablespace = Assert.Single(await admin.GetTablespacesAsync(), t => t.Name == DatabaseName);
            var user = await admin.CreateUserAsync("session_admin_reader", "session-pass");
            try
            {
                await admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use);

                using (var readerSession = factory.Open(user.Name, "session-pass", DatabaseName))
                {
                    var sessionAdmin = readerSession.GetService<IHbAdminService>();
                    await Assert.ThrowsAsync<HbException>(() => sessionAdmin.GetUsersAsync());
                }

                using (var rootSession = factory.Open("admin", AdminPassword, DatabaseName))
                {
                    var sessionAdmin = rootSession.GetService<IHbAdminService>();
                    Assert.NotEmpty(await sessionAdmin.GetUsersAsync());
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Accounts_UpdateDelete_ValidatesReferencesAndNotifies()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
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
            await Assert.ThrowsAsync<HbException>(() => accounts.UpdateAccountAsync(duplicate));

            var immutable = await accounts.GetAccountAsync(articleId);
            immutable!.Code = "CHANGED";
            await Assert.ThrowsAsync<HbException>(() => accounts.UpdateAccountAsync(immutable));

            await Assert.ThrowsAsync<HbException>(() => accounts.DeleteAccountAsync(groupId));

            long transactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currencyId,
                CreditAccountId = articleId,
                Amount = 10m,
                Quantity = 1m
            });
            await Assert.ThrowsAsync<HbException>(() => accounts.DeleteAccountAsync(articleId));

            var usedCurrency = await accounts.GetAccountAsync(currencyId);
            usedCurrency!.CurrencyCode = "EUR";
            await Assert.ThrowsAsync<HbException>(() => accounts.UpdateAccountAsync(usedCurrency));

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
        public async Task Accounts_MoveAndMergeExpenseArticles_Validates()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();
            var transactions = session.GetService<ITransactionsService>();
            var notifier = session.GetService<IHbDataChangeNotifier>();
            var kinds = new List<HbDataChangeKind>();
            notifier.Changed += (_, e) => kinds.Add(e.Kind);

            int group1 = await accounts.AddAccountAsync(new Account { Code = "20.1", Name = "Group One", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int group2 = await accounts.AddAccountAsync(new Account { Code = "20.2", Name = "Group Two", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int group3 = await accounts.AddAccountAsync(new Account { Code = "20.3", Name = "Group Three", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int legacyGroup = await accounts.AddAccountAsync(new Account { Code = "21", Name = "Legacy", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            int coffee = await accounts.AddAccountAsync(new Account { Code = "20.1.1", Name = "Coffee", Description = "desc", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group1 });
            int tea = await accounts.AddAccountAsync(new Account { Code = "20.2.1", Name = "Tea", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group2 });
            int duplicateCoffee = await accounts.AddAccountAsync(new Account { Code = "20.2.2", Name = "Coffee", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group2 });
            int hidden = await accounts.AddAccountAsync(new Account { Code = "20.1.2", Name = ".Hidden", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group1 });
            int loose = await accounts.AddAccountAsync(new Account { Code = "U1", Name = "Loose", Kind = AccountKind.Article, Domain = AccountDomain.Expense });
            int currency = await accounts.AddAccountAsync(new Account { Code = "2.1", Name = "Dollar", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD" });

            await Assert.ThrowsAsync<HbException>(() => accounts.AddAccountAsync(new Account
            {
                Code = "21.1",
                Name = "Legacy item",
                Kind = AccountKind.Article,
                Domain = AccountDomain.Expense,
                ParentAccountId = legacyGroup
            }));
            await Assert.ThrowsAsync<HbException>(() => accounts.MoveExpenseArticleAsync(coffee, group2));
            await Assert.ThrowsAsync<HbException>(() => accounts.MoveExpenseArticleAsync(coffee, group1));
            await Assert.ThrowsAsync<HbException>(() => accounts.MoveExpenseArticleAsync(group1, group3));
            await Assert.ThrowsAsync<HbException>(() => accounts.MoveExpenseArticleAsync(coffee, tea));
            await Assert.ThrowsAsync<HbException>(() => accounts.MoveExpenseArticleAsync(coffee, legacyGroup));

            await accounts.MoveExpenseArticleAsync(hidden, group3);
            var movedHidden = await accounts.GetAccountAsync(hidden);
            Assert.NotNull(movedHidden);
            Assert.Equal(".Hidden", movedHidden!.Name);
            Assert.Equal(group3, movedHidden.ParentAccountId);
            Assert.Equal("20.3.1", movedHidden.Code);

            await accounts.MoveExpenseArticleAsync(coffee, group3);
            var movedCoffee = await accounts.GetAccountAsync(coffee);
            Assert.Equal("Coffee", movedCoffee!.Name);
            Assert.Equal("desc", movedCoffee.Description);
            Assert.Equal(group3, movedCoffee.ParentAccountId);
            Assert.Equal("20.3.2", movedCoffee.Code);

            await accounts.MoveExpenseArticleAsync(loose, group1);
            var movedLoose = await accounts.GetAccountAsync(loose);
            Assert.Equal(group1, movedLoose!.ParentAccountId);
            Assert.Equal("20.1.1", movedLoose.Code);

            await Assert.ThrowsAsync<HbException>(() => accounts.MergeExpenseArticlesAsync(coffee, coffee));
            await Assert.ThrowsAsync<HbException>(() => accounts.MergeExpenseArticlesAsync(group1, coffee));

            long debitTransactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = loose,
                CreditAccountId = currency,
                Amount = 3m,
                Quantity = 1m
            });
            await Assert.ThrowsAsync<HbException>(() => accounts.MergeExpenseArticlesAsync(loose, tea));
            await transactions.DeleteTransactionAsync(debitTransactionId);

            int pairSource = await accounts.AddAccountAsync(new Account { Code = "20.3.3", Name = "Pair Source", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group3 });
            long pairTransactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = tea,
                CreditAccountId = pairSource,
                Amount = 4m,
                Quantity = 1m
            });
            await Assert.ThrowsAsync<HbException>(() => accounts.MergeExpenseArticlesAsync(pairSource, tea));
            await transactions.DeleteTransactionAsync(pairTransactionId);

            int zeroArticle = await accounts.AddAccountAsync(new Account { Code = "20.1.2", Name = "Zero", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = group1 });
            Assert.Equal(0, await accounts.MergeExpenseArticlesAsync(zeroArticle, tea));
            Assert.Null(await accounts.GetAccountAsync(zeroArticle));
            Assert.NotNull(await accounts.GetAccountAsync(pairSource));

            long transactionId = await transactions.AddTransactionAsync(new Transaction
            {
                Date = new DateTime(2026, 9, 18),
                DebitAccountId = currency,
                CreditAccountId = coffee,
                Amount = 10m,
                Quantity = 1m
            });

            kinds.Clear();
            Assert.Equal(1, await accounts.MergeExpenseArticlesAsync(coffee, tea));
            Assert.Null(await accounts.GetAccountAsync(coffee));
            var merged = (await transactions.GetTransactionsAsync()).Single(t => t.Id == transactionId);
            Assert.Equal(currency, merged.DebitAccountId);
            Assert.Equal(tea, merged.CreditAccountId);
            Assert.Contains(HbDataChangeKind.Accounts, kinds);
            Assert.Contains(HbDataChangeKind.Transactions, kinds);

            await transactions.DeleteTransactionAsync(transactionId);
            await accounts.DeleteAccountAsync(duplicateCoffee);
            await accounts.DeleteAccountAsync(pairSource);
            await accounts.DeleteAccountAsync(tea);
            await accounts.DeleteAccountAsync(movedHidden.Id);
            await accounts.DeleteAccountAsync(movedLoose.Id);
            await accounts.DeleteAccountAsync(currency);
            await accounts.DeleteAccountAsync(group3);
            await accounts.DeleteAccountAsync(group2);
            await accounts.DeleteAccountAsync(group1);
            await accounts.DeleteAccountAsync(legacyGroup);
            Assert.Empty(await accounts.GetAccountsAsync());
        }

        [Fact]
        public async Task Accounts_AddExpenseAccounts_RetriesConflictingCodes()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            using var session = factory.Open("admin", AdminPassword, DatabaseName);
            var accounts = session.GetService<IAccountsService>();

            var firstGroup = new Account { Code = "20.1", Name = "Group One", Kind = AccountKind.Group, Domain = AccountDomain.Expense };
            var secondGroup = new Account { Code = "20.1", Name = "Group Two", Kind = AccountKind.Group, Domain = AccountDomain.Expense };
            var firstGroupId = await accounts.AddAccountAsync(firstGroup);
            var secondGroupId = await accounts.AddAccountAsync(secondGroup);
            Assert.NotEqual(firstGroupId, secondGroupId);
            Assert.NotEqual(firstGroup.Code, secondGroup.Code);
            Assert.Equal("20.1", firstGroup.Code);
            Assert.Equal("20.2", secondGroup.Code);

            var firstArticle = new Account { Code = "20.1.1", Name = "Article One", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = firstGroupId };
            var secondArticle = new Account { Code = "20.1.1", Name = "Article Two", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = firstGroupId };
            var firstArticleId = await accounts.AddAccountAsync(firstArticle);
            var secondArticleId = await accounts.AddAccountAsync(secondArticle);
            Assert.NotEqual(firstArticleId, secondArticleId);
            Assert.Equal("20.1.1", firstArticle.Code);
            Assert.Equal("20.1.2", secondArticle.Code);

            Assert.Equal(4, (await accounts.GetAccountsAsync()).Select(a => a.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            await accounts.DeleteAccountAsync(firstArticleId);
            await accounts.DeleteAccountAsync(secondArticleId);
            await accounts.DeleteAccountAsync(firstGroupId);
            await accounts.DeleteAccountAsync(secondGroupId);
            Assert.Empty(await accounts.GetAccountsAsync());
        }

        [Fact]
        public async Task Admin_DeleteTablespace_RemovesCatalogAclAndDatabase()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var name = "del_test_" + suffix;
            var catalog = "HB_" + name;
            var user = await admin.CreateUserAsync("del_user_" + suffix, "del-pass");
            AdminTablespaceDto? created = null;
            try
            {
                created = await admin.CreateTablespaceAsync(name);
                Assert.True(DatabaseExists(catalog));
                await admin.GrantAclAsync(user.Id, created.Id, (int)AclPermission.Use);
                Assert.Contains(await admin.GetAclAsync(), a => a.SubjectId == user.Id && a.ObjectId == created.Id);

                await admin.DeleteTablespaceAsync(created.Id);

                Assert.DoesNotContain(await admin.GetTablespacesAsync(), t => t.Id == created.Id);
                Assert.DoesNotContain(await admin.GetAclAsync(), a => a.ObjectId == created.Id);
                Assert.False(DatabaseExists(catalog));

                await admin.DeleteTablespaceAsync(created.Id);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                if (created is not null)
                {
                    await admin.DeleteTablespaceAsync(created.Id);
                }

                DropDatabase(catalog);
            }
        }

        [Fact]
        public async Task Admin_DeleteTablespace_ProtectsSystemDatabase()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var name = "del_guard_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var id = InsertTablespace(name, SystemConnectionString);
            try
            {
                await Assert.ThrowsAsync<HbException>(() => admin.DeleteTablespaceAsync(id));
                Assert.Contains(await admin.GetTablespacesAsync(), t => t.Id == id);
                Assert.True(DatabaseExists(SystemDatabaseName));
            }
            finally
            {
                DeleteTablespaceRow(name);
            }
        }

        [Fact]
        public async Task Admin_DeleteTablespace_MissingId_IsIdempotent()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            await admin.DeleteTablespaceAsync(999999);
        }

        [Fact]
        public async Task Authentication_ChangePassword_ChangesHashAndLogin()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
            var name = "chpwd_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            try
            {
                await auth.ChangePasswordAsync(name, "old-pass", "new-pass");

                Assert.Throws<HbException>(() => factory.Login(name, "old-pass"));
                var login = factory.Login(name, "new-pass");
                Assert.NotNull(login);
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Authentication_ChangePassword_WrongCurrentPassword_Throws()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
            var name = "chpwd_wrong_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            try
            {
                var error = await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(name, "wrong-pass", "new-pass"));
                Assert.Equal("Неверный текущий пароль.", error.Message);

                Assert.NotNull(factory.Login(name, "old-pass"));
                Assert.Throws<HbException>(() => factory.Login(name, "new-pass"));
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }

        [Fact]
        public async Task Authentication_ChangePassword_ValidatesInput()
        {
            using var factory = HbBootstrap.CreateSessionFactory(SystemConnectionString);
            var admin = (IHbAdminService)factory.GetSystemService(typeof(IHbAdminService));
            var auth = (IAuthenticationService)factory.GetSystemService(typeof(IAuthenticationService));
            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync("chpwd_input_" + suffix, "old-pass");
            var group = await admin.CreateGroupAsync("chpwd_group_" + suffix);
            try
            {
                await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(user.Name, "old-pass", string.Empty));
                await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(user.Name, "wrong-pass", "new-pass"));
                await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync("chpwd_missing_" + suffix, "old-pass", "new-pass"));
                await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(group.Name, "old-pass", "new-pass"));

                Assert.NotNull(factory.Login(user.Name, "old-pass"));
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
                await admin.RemoveSubjectAsync(group.Id);
            }
        }

        private static bool DatabaseExists(string databaseName)
        {
            using var connection = new SqlConnection(MasterConnectionString);
            connection.Open();
            using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
            command.Parameters.AddWithValue("@name", databaseName);
            var result = command.ExecuteScalar();
            return result is not null && result != DBNull.Value;
        }

        private static int InsertTablespace(string name, string connectionString)
        {
            using var connection = new SqlConnection(SystemConnectionString);
            connection.Open();
            using var command = new SqlCommand(
                "INSERT INTO dbo.Tablespaces (Name, ConnectionString) VALUES (@name, @cs); SELECT CAST(SCOPE_IDENTITY() AS int);",
                connection);
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@cs", connectionString);
            return (int)command.ExecuteScalar()!;
        }

        private static void DeleteTablespaceRow(string name)
        {
            using var connection = new SqlConnection(SystemConnectionString);
            connection.Open();
            using var command = new SqlCommand("DELETE FROM dbo.Tablespaces WHERE Name = @name", connection);
            command.Parameters.AddWithValue("@name", name);
            command.ExecuteNonQuery();
        }

        private static void InsertAclRow(int subjectId, int objectId, int permissions)
        {
            using var connection = new SqlConnection(SystemConnectionString);
            connection.Open();
            using var command = new SqlCommand("INSERT INTO dbo.Acl (SubjectId, ObjectId, Permissions) VALUES (@subject, @object, @permissions)", connection);
            command.Parameters.AddWithValue("@subject", subjectId);
            command.Parameters.AddWithValue("@object", objectId);
            command.Parameters.AddWithValue("@permissions", permissions);
            command.ExecuteNonQuery();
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

        private void DropDatabase(string databaseName)
        {
            using var connection = new SqlConnection(MasterConnectionString);
            connection.Open();

            var sql = "IF DB_ID(N'" + databaseName + "') IS NOT NULL " +
                      "BEGIN ALTER DATABASE [" + databaseName + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                      "DROP DATABASE [" + databaseName + "]; END";

            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private void CleanupFiles()
        {
            foreach (var path in new[] { _dataFilePath, _logFilePath, _systemDataFilePath, _systemLogFilePath })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
