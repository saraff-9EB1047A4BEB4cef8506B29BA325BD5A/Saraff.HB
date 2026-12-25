using System.Globalization;
using System.Text;
using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Domain;
using HB.Infrastructure.Remote;
using HB.Localization;

namespace HB.Client.Tree
{
    internal static class Program
    {
        private static readonly object LogLock = new();
        private static string _transport = "inproc";

        [STAThread]
        private static void Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            System.Windows.Forms.Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            var user = "ADMIN";
            var password = "admin123";
            string? themeArg = null;
            string? langArg = null;
            string? configArg = null;
            var overrides = new ClientOverrides();

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--master": overrides.Master = args[++i]; break;
                    case "--system-db": overrides.SystemDatabase = args[++i]; break;
                    case "--tenant-db": overrides.TenantDatabase = args[++i]; break;
                    case "--tablespace": overrides.Tablespace = args[++i]; break;
                    case "--data-dir": overrides.DataDirectory = args[++i]; break;
                    case "--transport": overrides.Transport = args[++i]; break;
                    case "--server": overrides.ServerUrl = args[++i]; break;
                    case "--config": configArg = args[++i]; break;
                    case "--theme": themeArg = args[++i]; break;
                    case "--lang": langArg = args[++i]; break;
                }
            }

            var configPath = configArg
                ?? Environment.GetEnvironmentVariable(InstallationSettingsService.EnvironmentVariable)
                ?? InstallationSettingsService.DefaultFilePath;
            var installationSettings = new InstallationSettingsService(configPath).Load();
            var effective = InstallationSettingsService.Resolve(installationSettings, overrides);

            _transport = effective.Transport;
            var master = effective.Master;
            var systemDb = effective.SystemDatabase;
            var tenantDb = effective.TenantDatabase;
            var tablespaceName = effective.Tablespace;
            var dataDir = effective.DataDirectory;
            var serverUrl = effective.ServerUrl;

            var settingsService = new UiSettingsService();
            var uiSettings = settingsService.Load();
            var languageOverridden = TryParseLanguage(langArg, out var overrideLanguage);
            var languagePreference = languageOverridden ? overrideLanguage : uiSettings.Language;
            HbLocalization.Apply(languagePreference);

            var systemCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + systemDb + ";Integrated Security=true;TrustServerCertificate=true";
            var tenantCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + tenantDb + ";Integrated Security=true;TrustServerCertificate=true";

            if (args.Contains("--demo") || args.Contains("--selftest"))
            {
                DemoSeeder.Seed(master, systemDb, systemCs, tenantDb, tenantCs, tablespaceName, dataDir);
            }

            using var factory = CreateFactory(serverUrl, systemCs);

            if (args.Contains("--selftest") || args.Contains("--currency"))
            {
                var login = factory.Login(user, password);
                if (login.Tablespaces.Count == 0)
                {
                    Console.WriteLine("SELFTEST FAIL: no tablespaces");
                    Environment.ExitCode = 1;
                    return;
                }

                var context = new HbTreeContext(factory, user, password, login);

                if (args.Contains("--currency"))
                {
                    CheckCurrency(context);
                    return;
                }

                RunSelftest(context, serverUrl);
                return;
            }

            var themeOverridden = TryParseTheme(themeArg, out var overrideTheme);
            var themePreference = themeOverridden ? overrideTheme : uiSettings.Theme;

            if (!args.Contains("--demo") && !args.Contains("--selftest") && !args.Contains("--currency"))
            {
                UserBackup.Schedule(effective, installationSettings.Backup, configPath);
            }

            ApplicationConfiguration.Initialize();
            HbThemeManager.Apply(themePreference);

            var loginUser = string.IsNullOrWhiteSpace(uiSettings.LastUser) ? user : uiSettings.LastUser;
            using var loginForm = new TreeLoginForm(factory, loginUser, args.Contains("--demo") ? password : "");
            if (loginForm.ShowDialog() == DialogResult.OK && loginForm.Login is { } loginInfo)
            {
                var enteredUser = loginForm.UserName.Trim();
                if (enteredUser.Length > 0)
                {
                    settingsService.Update(settings => settings.LastUser = enteredUser);
                }

                using var main = new TreeMainForm(
                    new HbTreeContext(factory, loginForm.UserName, loginForm.Password, loginInfo),
                    themePreference,
                    themeOverridden || languageOverridden ? null : settingsService,
                    languagePreference);
                System.Windows.Forms.Application.Run(main);
            }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            ReportException(HbText.Get(HbKeys.Tree.Error.UiUnhandled), e.Exception, terminating: false);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception
                ?? new Exception(e.ExceptionObject?.ToString() ?? HbText.Get(HbKeys.Tree.Error.Unknown));
            ReportException(HbText.Get(HbKeys.Tree.Error.AppUnhandled), exception, e.IsTerminating);
        }

        private static void ReportException(string title, Exception exception, bool terminating)
        {
            string? logPath = null;
            try
            {
                var directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SARAFF", "HB 3.0", "logs");
                Directory.CreateDirectory(directory);
                logPath = Path.Combine(directory, "errors-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {title} (terminating={terminating}){Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}";
                lock (LogLock)
                {
                    File.AppendAllText(logPath, entry, Encoding.UTF8);
                }
            }
            catch
            {
            }

            var message = exception.Message;
            if (!string.IsNullOrWhiteSpace(logPath))
            {
                message += Environment.NewLine + Environment.NewLine + HbText.Get(HbKeys.Tree.Error.DetailsSavedTo) + logPath;
            }

            try
            {
                MessageBox.Show(message, HbText.Get(HbKeys.Tree.Error.DialogTitle), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
            }
        }

        private static bool TryParseLanguage(string? value, out HbLanguage language)
            => HbLocalization.TryParse(value, out language);

        private static bool TryParseTheme(string? value, out HbThemePreference preference)
        {
            switch (value?.Trim().ToLowerInvariant())
            {
                case "dark":
                    preference = HbThemePreference.Dark;
                    return true;
                case "light":
                    preference = HbThemePreference.Light;
                    return true;
                case "system":
                    preference = HbThemePreference.System;
                    return true;
                default:
                    preference = HbThemePreference.System;
                    return false;
            }
        }

        private static IHbSessionFactory CreateFactory(string serverUrl, string systemCs)
            => string.Equals(_transport, "http", StringComparison.OrdinalIgnoreCase)
                ? new HbRemoteSessionFactory(serverUrl)
                : HbBootstrap.CreateSessionFactory(systemCs);

        private static void CheckCurrency(HbTreeContext context)
        {
            try
            {
                var catalog = context.Factory.GetSystemService(typeof(ICurrencyProviderCatalog)) as ICurrencyProviderCatalog;
                if (catalog is null)
                {
                    Console.WriteLine("CURRENCY: каталог недоступен");
                    return;
                }

                foreach (var provider in catalog.Providers)
                {
                    var rates = provider.GetRatesAsync(DateTime.Today).GetAwaiter().GetResult();
                    var usd = rates.FirstOrDefault(r => r.Abbreviation == "USD");
                    var eur = rates.FirstOrDefault(r => r.Abbreviation == "EUR");

                    string currenciesInfo;
                    try
                    {
                        var currencies = provider.GetCurrenciesAsync().GetAwaiter().GetResult();
                        var hasUsd = currencies.Any(c => string.Equals(c.Abbreviation, "USD", StringComparison.OrdinalIgnoreCase));
                        var hasEur = currencies.Any(c => string.Equals(c.Abbreviation, "EUR", StringComparison.OrdinalIgnoreCase));
                        currenciesInfo = $"валют={currencies.Count}, USD={hasUsd}, EUR={hasEur}";
                    }
                    catch (Exception ex)
                    {
                        currenciesInfo = "валют=ERROR: " + ex.Message;
                    }

                    Console.WriteLine($"CURRENCY {provider.Name}: {currenciesInfo}, курсов={rates.Count}, USD={usd?.Rate}, EUR={eur?.Rate}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("CURRENCY ERROR: " + ex.Message);
            }
        }

        private static void RunSelftest(HbTreeContext context, string serverUrl)
        {
            var root = new RootNode { Context = context };
            int tablespaces = 0, expenses = 0, profits = 0, currency = 0, deposits = 0, liabilities = 0, reports = 0, olap = 0;
            int usersCount = 0, groupsCount = 0, adminTablespaces = 0, aclCount = 0;

            foreach (var child in root.GetChildren())
            {
                if (child is not TablespacesNode ts)
                {
                    continue;
                }

                var tablespaceList = ts.GetChildren().ToList();
                tablespaces = tablespaceList.Count;

                foreach (var tablespace in tablespaceList)
                {
                    foreach (var branch in ((TablespaceNode)tablespace).GetChildren())
                    {
                        switch (branch)
                        {
                            case ExpensesNode e:
                                expenses = CountOperations(e);
                                break;
                            case ProfitsNode p:
                                profits = CountOperations(p);
                                break;
                            case CurrencyOperationsNode c:
                                currency = CountOperations(c);
                                break;
                            case DepositsNode d:
                                deposits = CountOperations(d);
                                break;
                            case LiabilitiesNode l:
                                liabilities = CountOperations(l);
                                break;
                            case ReportsNode report:
                                reports = report.GetChildren().Count();
                                break;
                            case OlapReportsNode olapReports:
                                foreach (var item in olapReports.GetChildren().OfType<OlapReportNode>())
                                {
                                    using (item) { olap++; }
                                }
                                break;
                        }
                    }
                }
            }

            foreach (var child in root.GetChildren())
            {
                if (child is AdminNode admin)
                {
                    foreach (var section in admin.GetChildren())
                    {
                        switch (section)
                        {
                            case AdminUsersNode u:
                                usersCount = u.GetChildren().Count();
                                break;
                            case AdminGroupsNode g:
                                groupsCount = g.GetChildren().Count();
                                break;
                            case AdminTablespacesNode t:
                                adminTablespaces = t.GetChildren().Count();
                                break;
                            case AdminAclNode a:
                                aclCount = a.GetChildren().Count();
                                break;
                        }
                    }
                }
            }

            if (context.Factory.GetSystemService(typeof(IHbAdminService)) is IHbAdminService adminService)
            {
                CheckAcl(adminService);
                CheckMemberships(adminService);
                CheckTablespaceDelete(adminService);
                CheckChangePassword(adminService, context, serverUrl);
            }

            int balanceCount = 0;
            string? activeBase = null;
            bool editDeleteOk = false;
            if (context.Tablespaces.Count > 0)
            {
                var session = context.GetSession(context.Tablespaces[0]);
                if (session.GetService(typeof(ICurrencyBalanceService)) is ICurrencyBalanceService balanceService)
                {
                    balanceCount = balanceService.GetBalancesAsync(DateTime.Today).GetAwaiter().GetResult().Count;
                }
                if (session.GetService(typeof(IBaseCurrencyService)) is IBaseCurrencyService baseService)
                {
                    activeBase = baseService.GetActiveBaseCurrencyAsync().GetAwaiter().GetResult();
                }

                if (session.GetService(typeof(ITransactionsService)) is ITransactionsService txService
                    && session.GetService(typeof(IAccountsService)) is IAccountsService acctService)
                {
                    var accounts = acctService.GetAccountsAsync().GetAwaiter().GetResult();
                    CheckDepositOperations(session.GetService<ICurrencyBalanceService>(), txService, accounts);
                    CheckLiabilityOperations(session.GetService<ICurrencyBalanceService>(), txService, accounts);
                    CheckDenominationOperation(session.GetService<ICurrencyBalanceService>(), txService, accounts);
                    CheckAccountProperties(acctService, txService);
                    CheckExpensePropertiesOperations(acctService, txService);
                    var currencyAccount = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Currency && !string.IsNullOrEmpty(a.CurrencyCode));
                    var article = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article);
                    if (currencyAccount is not null && article is not null)
                    {
                        long id = txService.AddTransactionAsync(new Transaction
                        {
                            Date = DateTime.Today,
                            DebitAccountId = currencyAccount.Id,
                            CreditAccountId = article.Id,
                            Amount = 7.77m,
                            Quantity = 1m,
                            OperationKind = OperationKind.None
                        }).GetAwaiter().GetResult();

                        txService.UpdateTransactionAsync(new Transaction
                        {
                            Id = id,
                            Date = DateTime.Today,
                            DebitAccountId = currencyAccount.Id,
                            CreditAccountId = article.Id,
                            Amount = 8.88m,
                            Quantity = 1m,
                            OperationKind = OperationKind.None
                        }).GetAwaiter().GetResult();

                        var edited = txService.GetTransactionsAsync().GetAwaiter().GetResult().FirstOrDefault(t => t.Id == id);
                        bool editOk = edited is not null && edited.Amount == 8.88m;

                        txService.DeleteTransactionAsync(id).GetAwaiter().GetResult();
                        bool deleteOk = txService.GetTransactionsAsync().GetAwaiter().GetResult().All(t => t.Id != id);

                        editDeleteOk = editOk && deleteOk;
                    }
                }
            }

            Console.WriteLine($"SELFTEST edit/delete: {editDeleteOk}");
            CheckLocalization(context, tablespaces);
            Console.WriteLine($"SELFTEST OK: tablespaces={tablespaces}, expenses={expenses}, profits={profits}, currency={currency}, deposits={deposits}, liabilities={liabilities}, reports={reports}, olap={olap}, balances={balanceCount}, activeBase={activeBase}, admin: users={usersCount}, groups={groupsCount}, tablespaces={adminTablespaces}, acl={aclCount}, isRoot={context.IsRoot} (transport={_transport})");
        }

        private static void CheckLocalization(HbTreeContext context, int tablespaceCount)
        {
            if (tablespaceCount == 0 || context.Tablespaces.Count == 0)
            {
                Console.WriteLine("SELFTEST localization: skipped (no tablespaces)");
                return;
            }

            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST localization: {step} failed");
                }
            }

            var savedUi = CultureInfo.CurrentUICulture;
            try
            {
                var session = context.GetSession(context.Tablespaces[0]);
                var reportProvider = session.GetService<IHbReportProvider>();
                var olapProvider = session.GetService<IHbOlapReportProvider>();
                var accounts = session.GetService<IAccountsService>();

                CultureInfo.CurrentUICulture = HbLocalization.RussianCulture;
                var ruTitle = HbProductInfo.TreeTitle;
                var ruError = CatchMessage(() => accounts.DeleteAccountAsync(987654).GetAwaiter().GetResult());
                (string Path, string Name)[] ruNodes;
                using (var reporter = reportProvider.GetReporter(null, null))
                {
                    ruNodes = reporter.GetReportNodes(null).Select(n => (n.Path, n.Name)).ToArray();
                }

                string? ruOlapName;
                var ruOlapReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Year, null, null);
                try
                {
                    ruOlapName = ruOlapReports.FirstOrDefault(r => r.Code == "expenses")?.DimensionName;
                }
                finally
                {
                    foreach (var report in ruOlapReports) report.Dispose();
                }

                CultureInfo.CurrentUICulture = HbLocalization.EnglishCulture;
                var enTitle = HbProductInfo.TreeTitle;
                var enError = CatchMessage(() => accounts.DeleteAccountAsync(987654).GetAwaiter().GetResult());
                (string Path, string Name)[] enNodes;
                using (var reporter = reportProvider.GetReporter(null, null))
                {
                    enNodes = reporter.GetReportNodes(null).Select(n => (n.Path, n.Name)).ToArray();
                }

                string? enOlapName;
                var enOlapReports = olapProvider.GetOlapReports(HbOlapDetailLevel.Year, null, null);
                try
                {
                    enOlapName = enOlapReports.FirstOrDefault(r => r.Code == "expenses")?.DimensionName;
                }
                finally
                {
                    foreach (var report in enOlapReports) report.Dispose();
                }

                Check(ruTitle == "Домашняя бухгалтерия HB " + HbProductInfo.VersionShort + " — дерево", "ru title");
                Check(enTitle == "HomeBuh " + HbProductInfo.VersionShort + " — tree", "en title");
                Check(ruError == "Счёт не найден.", "ru error");
                Check(enError == "Account not found.", "en error");
                Check(ruNodes.Length == enNodes.Length
                    && ruNodes.Select(n => n.Path).SequenceEqual(enNodes.Select(n => n.Path)), "paths");
                Check(ruNodes.Any(n => n.Path == "expenses" && n.Name == "Расходы")
                    && enNodes.Any(n => n.Path == "expenses" && n.Name == "Expenses"), "report names");
                Check(ruOlapName == "Расходы" && enOlapName == "Expenses", "olap names");
                Console.WriteLine("SELFTEST localization: OK");
            }
            finally
            {
                CultureInfo.CurrentUICulture = savedUi;
            }
        }

        private static string CatchMessage(Action action)
        {
            try
            {
                action();
                return string.Empty;
            }
            catch (HbException ex)
            {
                return ex.Message;
            }
        }

        private static void CheckAcl(IHbAdminService admin)
        {
            var tablespaces = admin.GetTablespacesAsync().GetAwaiter().GetResult();
            if (tablespaces.Count == 0)
            {
                Console.WriteLine("SELFTEST acl: skipped (no tablespaces)");
                return;
            }

            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST acl: {step} failed");
                }
            }

            var name = "acl_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            AdminSubjectDto? user = null;
            try
            {
                user = admin.CreateUserAsync(name, "acl-selftest-pass").GetAwaiter().GetResult();
                var tablespace = tablespaces[0];
                var granted = admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use).GetAwaiter().GetResult();
                Check(granted.Id > 0 && granted.SubjectId == user.Id && granted.ObjectId == tablespace.Id && granted.Permissions != 0, "grant");

                var entries = admin.GetAclAsync().GetAwaiter().GetResult();
                Check(entries.Count(e => e.SubjectId == user.Id && e.ObjectId == tablespace.Id) == 1, "grant listing");

                var again = admin.GrantAclAsync(user.Id, tablespace.Id, (int)AclPermission.Use).GetAwaiter().GetResult();
                entries = admin.GetAclAsync().GetAwaiter().GetResult();
                Check(again.Id == granted.Id && entries.Count(e => e.SubjectId == user.Id && e.ObjectId == tablespace.Id) == 1, "idempotent grant");

                admin.RevokeAclAsync(granted.Id).GetAwaiter().GetResult();
                entries = admin.GetAclAsync().GetAwaiter().GetResult();
                Check(entries.All(e => e.SubjectId != user.Id || e.ObjectId != tablespace.Id), "revoke");
                Console.WriteLine("SELFTEST acl: OK");
            }
            finally
            {
                if (user is not null)
                {
                    admin.RemoveSubjectAsync(user.Id).GetAwaiter().GetResult();
                    var leftovers = admin.GetAclAsync().GetAwaiter().GetResult();
                    Check(leftovers.All(e => e.SubjectId != user.Id), "remove subject cleanup");
                }
            }
        }

        private static void CheckMemberships(IHbAdminService admin)
        {
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST membership: {step} failed");
                }
            }

            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            AdminSubjectDto? user = null;
            AdminSubjectDto? group = null;
            try
            {
                user = admin.CreateUserAsync("mem_selftest_" + suffix, "mem-selftest-pass").GetAwaiter().GetResult();
                group = admin.CreateGroupAsync("mem_group_selftest_" + suffix).GetAwaiter().GetResult();
                var added = admin.AddMembershipAsync(group.Id, user.Id).GetAwaiter().GetResult();
                Check(added.Id > 0 && added.GroupId == group.Id && added.SubjectId == user.Id, "add");

                var entries = admin.GetMembershipsAsync().GetAwaiter().GetResult();
                Check(entries.Count(m => m.GroupId == group.Id && m.SubjectId == user.Id) == 1, "add listing");

                var again = admin.AddMembershipAsync(group.Id, user.Id).GetAwaiter().GetResult();
                entries = admin.GetMembershipsAsync().GetAwaiter().GetResult();
                Check(again.Id == added.Id && entries.Count(m => m.GroupId == group.Id && m.SubjectId == user.Id) == 1, "idempotent add");

                admin.RemoveMembershipAsync(added.Id).GetAwaiter().GetResult();
                entries = admin.GetMembershipsAsync().GetAwaiter().GetResult();
                Check(entries.All(m => m.GroupId != group.Id || m.SubjectId != user.Id), "remove");
                Console.WriteLine("SELFTEST membership: OK");
            }
            finally
            {
                if (group is not null)
                {
                    admin.RemoveSubjectAsync(group.Id).GetAwaiter().GetResult();
                    Check(admin.GetMembershipsAsync().GetAwaiter().GetResult().All(m => m.GroupId != group.Id), "remove group cleanup");
                }

                if (user is not null)
                {
                    admin.RemoveSubjectAsync(user.Id).GetAwaiter().GetResult();
                    Check(admin.GetMembershipsAsync().GetAwaiter().GetResult().All(m => m.SubjectId != user.Id), "remove user cleanup");
                }
            }
        }

        private static void CheckTablespaceDelete(IHbAdminService admin)
        {
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST tablespace delete: {step} failed");
                }
            }

            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var name = "del_selftest_" + suffix;
            AdminTablespaceDto? created = null;
            AdminSubjectDto? user = null;
            try
            {
                created = admin.CreateTablespaceAsync(name).GetAwaiter().GetResult();
                Check(created.Id > 0, "create");
                user = admin.CreateUserAsync("del_selftest_user_" + suffix, "del-selftest-pass").GetAwaiter().GetResult();
                admin.GrantAclAsync(user.Id, created.Id, (int)AclPermission.Use).GetAwaiter().GetResult();

                admin.DeleteTablespaceAsync(created.Id).GetAwaiter().GetResult();
                Check(admin.GetTablespacesAsync().GetAwaiter().GetResult().All(t => t.Id != created.Id), "remove catalog");
                Check(admin.GetAclAsync().GetAwaiter().GetResult().All(a => a.ObjectId != created.Id), "remove acl");
                admin.DeleteTablespaceAsync(created.Id).GetAwaiter().GetResult();
                Console.WriteLine("SELFTEST tablespace delete: OK");
            }
            finally
            {
                if (created is not null)
                {
                    try
                    {
                        admin.DeleteTablespaceAsync(created.Id).GetAwaiter().GetResult();
                    }
                    catch
                    {
                    }
                }

                if (user is not null)
                {
                    admin.RemoveSubjectAsync(user.Id).GetAwaiter().GetResult();
                }
            }
        }

        private static void CheckChangePassword(IHbAdminService admin, HbTreeContext context, string serverUrl)
        {
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST change password: {step} failed");
                }
            }

            static bool ThrowsHbException(Action action)
            {
                try
                {
                    action();
                    return false;
                }
                catch (HbException)
                {
                    return true;
                }
            }

            var name = "chpwd_selftest_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            AdminSubjectDto? user = null;

            bool CanLogin(string password)
            {
                try
                {
                    if (string.Equals(_transport, "http", StringComparison.OrdinalIgnoreCase))
                    {
                        using var factory = new HbRemoteSessionFactory(serverUrl);
                        factory.Login(name, password);
                    }
                    else
                    {
                        context.Factory.Login(name, password);
                    }

                    return true;
                }
                catch (HbException)
                {
                    return false;
                }
            }

            void RunFlow(IAuthenticationService auth)
            {
                auth.ChangePasswordAsync(name, "old-pass", "new-pass").GetAwaiter().GetResult();
                Check(!CanLogin("old-pass") && CanLogin("new-pass"), "old password rejected, new accepted");

                Check(ThrowsHbException(() => auth.ChangePasswordAsync(name, "wrong-pass", "other-pass").GetAwaiter().GetResult()),
                    "wrong current password rejected");
                Check(CanLogin("new-pass"), "new password unchanged after failed change");
            }

            try
            {
                user = admin.CreateUserAsync(name, "old-pass").GetAwaiter().GetResult();
                if (string.Equals(_transport, "http", StringComparison.OrdinalIgnoreCase))
                {
                    using var userFactory = new HbRemoteSessionFactory(serverUrl);
                    userFactory.Login(name, "old-pass");
                    RunFlow((IAuthenticationService)userFactory.GetSystemService(typeof(IAuthenticationService)));
                }
                else
                {
                    RunFlow((IAuthenticationService)context.Factory.GetSystemService(typeof(IAuthenticationService)));
                }

                Console.WriteLine("SELFTEST change password: OK");
            }
            finally
            {
                if (user is not null)
                {
                    admin.RemoveSubjectAsync(user.Id).GetAwaiter().GetResult();
                }
            }
        }

        private static void CheckDepositOperations(ICurrencyBalanceService balances, ITransactionsService transactions, IReadOnlyList<Account> accounts)
        {
            var deposit = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Deposit && a.Kind == AccountKind.Article);
            var currency = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                && !string.IsNullOrWhiteSpace(a.CurrencyCode));
            if (deposit is null || currency is null)
            {
                Console.WriteLine("SELFTEST deposit: skipped (no deposit or currency account)");
                return;
            }

            var today = DateTime.Today;
            decimal Balance() => balances.GetBalancesAsync(today).GetAwaiter().GetResult()
                .FirstOrDefault(b => b.Currency == currency.CurrencyCode)?.Amount ?? 0m;

            Transaction Read(long id) => transactions.GetTransactionsAsync().GetAwaiter().GetResult().Single(t => t.Id == id);
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST deposit: {step} failed");
                }
            }

            var before = Balance();
            var draft = new DepositDraft(today, deposit, OperationKind.DepositTopUp, 7.1234m, currency);
            var id = transactions.AddTransactionAsync(draft.ToTransaction(null)).GetAwaiter().GetResult();
            try
            {
                var original = Read(id);
                Check(original.OperationKind == draft.Kind && original.Amount == draft.Amount
                    && DepositDraft.GetAccountIds(original) == (deposit.Id, currency.Id)
                    && Balance() == before - draft.Amount, "top-up");

                using var form = new DepositOperationForm(accounts, today, original, _ => { },
                    (_, _) => throw new InvalidOperationException());
                Check(form.AcceptButton is Button { Enabled: true }, "prefill edit form");

                var withdrawal = draft with { Date = today.AddDays(-1), Kind = OperationKind.DepositWithdrawal, Amount = 2.5m };
                transactions.UpdateTransactionAsync(withdrawal.ToTransaction(original)).GetAwaiter().GetResult();
                var edited = Read(id);
                Check(edited.Date == withdrawal.Date && edited.OperationKind == withdrawal.Kind && edited.Amount == withdrawal.Amount
                    && DepositDraft.GetAccountIds(edited) == (deposit.Id, currency.Id)
                    && Balance() == before + withdrawal.Amount, "edit to withdrawal");

                var interest = draft with { Kind = OperationKind.DepositInterest, Amount = 1.5m };
                transactions.UpdateTransactionAsync(interest.ToTransaction(edited)).GetAwaiter().GetResult();
                var accrued = Read(id);
                Check(accrued.OperationKind == interest.Kind && accrued.Amount == interest.Amount
                    && DepositDraft.GetAccountIds(accrued) == (deposit.Id, currency.Id)
                    && Balance() == before, "edit to interest");
            }
            finally
            {
                transactions.DeleteTransactionAsync(id).GetAwaiter().GetResult();
            }

            Check(transactions.GetTransactionsAsync().GetAwaiter().GetResult().All(t => t.Id != id)
                && Balance() == before, "delete");
            Console.WriteLine("SELFTEST deposit: OK");
        }

        private static void CheckLiabilityOperations(ICurrencyBalanceService balances, ITransactionsService transactions, IReadOnlyList<Account> accounts)
        {
            var currency = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                && !string.IsNullOrWhiteSpace(a.CurrencyCode));
            var debtor = accounts.FirstOrDefault(a => LiabilityDraft.IsCounterparty(a, OperationKind.Receivable));
            var creditor = accounts.FirstOrDefault(a => LiabilityDraft.IsCounterparty(a, OperationKind.Payable));
            if (currency is null || debtor is null || creditor is null)
            {
                Console.WriteLine("SELFTEST liability: skipped (missing demo accounts)");
                return;
            }

            var today = DateTime.Today;
            decimal Balance() => balances.GetBalancesAsync(today).GetAwaiter().GetResult()
                .FirstOrDefault(b => b.Currency == currency.CurrencyCode)?.Amount ?? 0m;
            Transaction Read(long id) => transactions.GetTransactionsAsync().GetAwaiter().GetResult().Single(t => t.Id == id);
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST liability: {step} failed");
                }
            }

            var before = Balance();
            foreach (var (kind, counterparty, direction) in new[]
            {
                (OperationKind.Receivable, debtor, -1), (OperationKind.ReceivableRepayment, debtor, 1),
                (OperationKind.Payable, creditor, 1), (OperationKind.PayableRepayment, creditor, -1)
            })
            {
                var draft = new LiabilityDraft(today, kind, counterparty, 7.1234m, currency);
                var id = transactions.AddTransactionAsync(draft.ToTransaction(null)).GetAwaiter().GetResult();
                try
                {
                    var original = Read(id);
                    Check(original.OperationKind == kind && original.Amount == draft.Amount
                        && LiabilityDraft.GetAccountIds(original) == (counterparty.Id, currency.Id)
                        && Balance() == before + direction * draft.Amount, $"add {kind}");

                    using var form = new LiabilityOperationForm(accounts, today, original, _ => { },
                        (_, _, _) => throw new InvalidOperationException());
                    var operation = form.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == HbText.Get(HbKeys.Tree.Form.Operation));
                    Check(form.AcceptButton is Button { Enabled: true } && !operation.Enabled
                        && operation.Text == LiabilityDraft.GetLabel(kind), $"prefill {kind}");

                    var changed = draft with { Date = today.AddDays(-1), Amount = 2.5m };
                    transactions.UpdateTransactionAsync(changed.ToTransaction(original)).GetAwaiter().GetResult();
                    var edited = Read(id);
                    Check(edited.Date == changed.Date && edited.OperationKind == kind && edited.Amount == changed.Amount
                        && edited.CounterpartyName == counterparty.Name && Balance() == before + direction * changed.Amount, $"edit {kind}");
                }
                finally
                {
                    transactions.DeleteTransactionAsync(id).GetAwaiter().GetResult();
                }

                Check(transactions.GetTransactionsAsync().GetAwaiter().GetResult().All(t => t.Id != id)
                    && Balance() == before, $"delete {kind}");
            }

            Console.WriteLine("SELFTEST liability: OK");
        }

        private static void CheckDenominationOperation(ICurrencyBalanceService balances, ITransactionsService transactions, IReadOnlyList<Account> accounts)
        {
            var baseGroup = accounts.FirstOrDefault(a => a.Code == "1");
            var baseAccounts = baseGroup is null
                ? new List<Account>()
                : accounts
                    .Where(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                        && !string.IsNullOrWhiteSpace(a.CurrencyCode) && a.ParentAccountId == baseGroup.Id)
                    .OrderBy(a => a.Code, new BaseCodeComparer())
                    .ToList();
            if (baseAccounts.Count < 2
                || string.Equals(baseAccounts[^2].CurrencyCode, baseAccounts[^1].CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("SELFTEST denomination: skipped (no two base currency accounts with different codes)");
                return;
            }

            var source = baseAccounts[^2];
            var destination = baseAccounts[^1];
            var today = DateTime.Today;
            decimal Balance(Account account) => balances.GetBalancesAsync(today).GetAwaiter().GetResult()
                .FirstOrDefault(b => string.Equals(b.Currency, account.CurrencyCode, StringComparison.OrdinalIgnoreCase))?.Amount ?? 0m;
            Transaction Read(long id) => transactions.GetTransactionsAsync().GetAwaiter().GetResult().Single(t => t.Id == id);
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST denomination: {step} failed");
                }
            }

            var beforeSource = Balance(source);
            var beforeDestination = Balance(destination);
            var draft = new CurrencyDraft(today, OperationKind.Denomination, source, 1000m, destination, 1m);
            var id = transactions.AddTransactionAsync(new Transaction
            {
                Date = draft.Date,
                DebitAccountId = draft.Source.Id,
                CreditAccountId = draft.Destination.Id,
                Amount = draft.SourceAmount,
                Quantity = draft.DestinationAmount,
                OperationKind = draft.Kind
            }).GetAwaiter().GetResult();
            try
            {
                var original = Read(id);
                Check(original.OperationKind == draft.Kind && original.Amount == draft.SourceAmount
                    && original.Quantity == draft.DestinationAmount
                    && Balance(source) == beforeSource - draft.SourceAmount
                    && Balance(destination) == beforeDestination + draft.DestinationAmount, "add");

                using var form = new CurrencyOperationForm(today, baseAccounts, destination, Array.Empty<Account>(), draft,
                    _ => { }, (_, _) => throw new InvalidOperationException());
                var sourceCombo = form.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == HbText.Get(HbKeys.Tree.Form.GiveCurrencyAccessible));
                var destinationCombo = form.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == HbText.Get(HbKeys.Tree.Form.ReceiveCurrencyAccessible));
                Check(form.AcceptButton is Button { Enabled: true }
                    && !sourceCombo.Enabled && !destinationCombo.Enabled
                    && form.SelectedSource?.Id == source.Id && form.SelectedDestination?.Id == destination.Id, "prefill edit form");

                var changed = draft with { Date = today.AddDays(-1), SourceAmount = 500m, DestinationAmount = 0.5m };
                transactions.UpdateTransactionAsync(new Transaction
                {
                    Id = original.Id,
                    Date = changed.Date,
                    DebitAccountId = changed.Source.Id,
                    CreditAccountId = changed.Destination.Id,
                    Amount = changed.SourceAmount,
                    Quantity = changed.DestinationAmount,
                    OperationKind = changed.Kind
                }).GetAwaiter().GetResult();
                var edited = Read(id);
                Check(edited.Date == changed.Date && edited.Amount == changed.SourceAmount
                    && edited.Quantity == changed.DestinationAmount
                    && Balance(source) == beforeSource - changed.SourceAmount
                    && Balance(destination) == beforeDestination + changed.DestinationAmount, "edit");
            }
            finally
            {
                transactions.DeleteTransactionAsync(id).GetAwaiter().GetResult();
            }

            Check(transactions.GetTransactionsAsync().GetAwaiter().GetResult().All(t => t.Id != id)
                && Balance(source) == beforeSource && Balance(destination) == beforeDestination, "delete");
            Console.WriteLine("SELFTEST denomination: OK");
        }

        private static void CheckAccountProperties(IAccountsService accounts, ITransactionsService transactions)
        {
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST account properties: {step} failed");
                }
            }

            static bool ThrowsHbException(Action action)
            {
                try
                {
                    action();
                    return false;
                }
                catch (HbException)
                {
                    return true;
                }
            }

            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var groupCode = "P" + suffix;
            int? groupId = null;
            int? articleId = null;
            long? transactionId = null;
            try
            {
                groupId = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode,
                    Name = "prop_group_" + suffix,
                    Kind = AccountKind.Group,
                    Domain = AccountDomain.Expense
                }).GetAwaiter().GetResult();
                articleId = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode + ".1",
                    Name = "prop_article_" + suffix,
                    Kind = AccountKind.Article,
                    Domain = AccountDomain.Expense,
                    ParentAccountId = groupId
                }).GetAwaiter().GetResult();

                var group = accounts.GetAccountAsync(groupId.Value).GetAwaiter().GetResult();
                Check(group is not null, "read group");
                group!.Name = "prop_group_renamed_" + suffix;
                accounts.UpdateAccountAsync(group).GetAwaiter().GetResult();
                var renamed = accounts.GetAccountAsync(groupId.Value).GetAwaiter().GetResult();
                Check(renamed?.Name == group.Name, "update group");

                Check(ThrowsHbException(() => accounts.DeleteAccountAsync(groupId.Value).GetAwaiter().GetResult()),
                    "delete non-empty group");

                transactionId = transactions.AddTransactionAsync(new Transaction
                {
                    Date = DateTime.Today,
                    DebitAccountId = groupId.Value,
                    CreditAccountId = articleId.Value,
                    Amount = 1m,
                    Quantity = 1m
                }).GetAwaiter().GetResult();
                Check(ThrowsHbException(() => accounts.DeleteAccountAsync(articleId.Value).GetAwaiter().GetResult()),
                    "delete referenced account");

                transactions.DeleteTransactionAsync(transactionId.Value).GetAwaiter().GetResult();
                transactionId = null;
                accounts.DeleteAccountAsync(articleId.Value).GetAwaiter().GetResult();
                var deletedArticleId = articleId.Value;
                articleId = null;
                accounts.DeleteAccountAsync(groupId.Value).GetAwaiter().GetResult();
                var deletedGroupId = groupId.Value;
                groupId = null;

                var remaining = accounts.GetAccountsAsync().GetAwaiter().GetResult();
                Check(remaining.All(a => a.Id != deletedArticleId && a.Id != deletedGroupId), "delete");
                Console.WriteLine("SELFTEST account properties: OK");
            }
            finally
            {
                if (transactionId.HasValue)
                {
                    try { transactions.DeleteTransactionAsync(transactionId.Value).GetAwaiter().GetResult(); } catch { }
                }

                if (articleId.HasValue)
                {
                    try { accounts.DeleteAccountAsync(articleId.Value).GetAwaiter().GetResult(); } catch { }
                }

                if (groupId.HasValue)
                {
                    try { accounts.DeleteAccountAsync(groupId.Value).GetAwaiter().GetResult(); } catch { }
                }
            }
        }

        private static void CheckExpensePropertiesOperations(IAccountsService accounts, ITransactionsService transactions)
        {
            static void Check(bool condition, string step)
            {
                if (!condition)
                {
                    throw new InvalidOperationException($"SELFTEST expense merge/move: {step} failed");
                }
            }

            static bool ThrowsHbException(Action action)
            {
                try
                {
                    action();
                    return false;
                }
                catch (HbException)
                {
                    return true;
                }
            }

            var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            var groupCode1 = "M1" + suffix;
            var groupCode2 = "M2" + suffix;
            var articles = new List<int>();
            var groups = new List<int>();
            var currencies = new List<int>();
            long? transactionId = null;
            try
            {
                int group1 = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode1,
                    Name = "merge_group1_" + suffix,
                    Kind = AccountKind.Group,
                    Domain = AccountDomain.Expense
                }).GetAwaiter().GetResult();
                groups.Add(group1);
                int group2 = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode2,
                    Name = "merge_group2_" + suffix,
                    Kind = AccountKind.Group,
                    Domain = AccountDomain.Expense
                }).GetAwaiter().GetResult();
                groups.Add(group2);

                int article1 = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode1 + ".1",
                    Name = "merge_article1_" + suffix,
                    Kind = AccountKind.Article,
                    Domain = AccountDomain.Expense,
                    ParentAccountId = group1
                }).GetAwaiter().GetResult();
                articles.Add(article1);
                int article2 = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode2 + ".1",
                    Name = "merge_article2_" + suffix,
                    Kind = AccountKind.Article,
                    Domain = AccountDomain.Expense,
                    ParentAccountId = group2
                }).GetAwaiter().GetResult();
                articles.Add(article2);

                accounts.MoveExpenseArticleAsync(article1, group2).GetAwaiter().GetResult();
                var moved = accounts.GetAccountAsync(article1).GetAwaiter().GetResult();
                Check(moved is not null
                    && moved.ParentAccountId == group2
                    && moved.Code.StartsWith(groupCode2 + ".", StringComparison.Ordinal)
                    && moved.Name == "merge_article1_" + suffix, "move");

                int duplicate = accounts.AddAccountAsync(new Account
                {
                    Code = groupCode1 + ".2",
                    Name = "merge_article1_" + suffix,
                    Kind = AccountKind.Article,
                    Domain = AccountDomain.Expense,
                    ParentAccountId = group1
                }).GetAwaiter().GetResult();
                articles.Add(duplicate);
                Check(ThrowsHbException(() => accounts.MoveExpenseArticleAsync(duplicate, group2).GetAwaiter().GetResult()),
                    "move duplicate name");

                int currency = accounts.AddAccountAsync(new Account
                {
                    Code = "MC" + suffix,
                    Name = "merge_currency_" + suffix,
                    Kind = AccountKind.Article,
                    Domain = AccountDomain.Currency,
                    CurrencyCode = "ZZZ"
                }).GetAwaiter().GetResult();
                currencies.Add(currency);

                transactionId = transactions.AddTransactionAsync(new Transaction
                {
                    Date = DateTime.Today,
                    DebitAccountId = currency,
                    CreditAccountId = article1,
                    Amount = 1m,
                    Quantity = 1m
                }).GetAwaiter().GetResult();

                var merged = accounts.MergeExpenseArticlesAsync(article1, article2).GetAwaiter().GetResult();
                Check(merged == 1, "merge count");
                Check(accounts.GetAccountAsync(article1).GetAwaiter().GetResult() is null, "merge source deleted");
                var transaction = transactions.GetTransactionsAsync().GetAwaiter().GetResult().Single(t => t.Id == transactionId.Value);
                Check(transaction.CreditAccountId == article2 && transaction.DebitAccountId == currency, "merge transaction reassigned");
                Check(ThrowsHbException(() => accounts.MergeExpenseArticlesAsync(article2, article2).GetAwaiter().GetResult()),
                    "merge self");

                Console.WriteLine("SELFTEST expense merge/move: OK");
            }
            finally
            {
                if (transactionId.HasValue)
                {
                    try { transactions.DeleteTransactionAsync(transactionId.Value).GetAwaiter().GetResult(); } catch { }
                }

                foreach (var id in articles)
                {
                    try { accounts.DeleteAccountAsync(id).GetAwaiter().GetResult(); } catch { }
                }

                foreach (var id in groups)
                {
                    try { accounts.DeleteAccountAsync(id).GetAwaiter().GetResult(); } catch { }
                }

                foreach (var id in currencies)
                {
                    try { accounts.DeleteAccountAsync(id).GetAwaiter().GetResult(); } catch { }
                }
            }
        }

        private static int CountOperations(OperationsBranchNode branch)
        {
            return branch.GetChildren().Sum(CountTreeNode);
        }

        private static int CountTreeNode(IHbTreeNode node)
        {
            return node is OperationNode ? 1 : node.GetChildren().Sum(CountTreeNode);
        }
    }
}
