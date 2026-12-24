using System.Diagnostics;
using System.Linq;
using HB.Domain;
using HB.Infrastructure.Data;
using HB.Infrastructure.Data.Entities;
using HB.Infrastructure.Data.Migration;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Import
{
    public static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            var master = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
            var systemDb = "HB_System";
            var dataDir = @"C:\Users\saraff\AppData\Local\Temp\kilo\hb-etl";
            var systemMdb = @"D:\build\_TEMP\C#\HomeBuh_2.0\HB.ServerSideComponents\Data\hb_dbms.mdb";
            var workMdb = @"D:\build\_TEMP\C#\HomeBuh_2.0\hb_work.mdb";
            var workName = "work_database";
            var workCatalog = "HB_work_database";

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--system": systemMdb = args[++i]; break;
                    case "--work": workMdb = args[++i]; break;
                    case "--work-name": workName = args[++i]; break;
                    case "--work-catalog": workCatalog = args[++i]; break;
                    case "--system-db": systemDb = args[++i]; break;
                    case "--data-dir": dataDir = args[++i]; break;
                }
            }

            EnsureLocalDb();

            var systemCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + systemDb + ";Integrated Security=true;TrustServerCertificate=true";
            var tenantCs = "Server=(localdb)\\MSSQLLocalDB;Database=" + workCatalog + ";Integrated Security=true;TrustServerCertificate=true";

            var sysInit = new SystemDbInitializer(master, systemDb, Path.Combine(dataDir, systemDb + ".mdf"), Path.Combine(dataDir, systemDb + "_log.ldf"));
            sysInit.Initialize();

            int users = 0, groups = 0, memberships = 0;
            using (var db = new HbDbConnection(systemCs))
            {
                var idMap = new Dictionary<int, int>();
                foreach (var user in AccessReader.ReadUsers(systemMdb))
                {
                    if (user.Password is not null)
                    {
                        Console.WriteLine("WARN: user '" + user.Name + "' has a legacy MD5 password; password reset is required.");
                    }

                    int newId = await db.DataConnection.InsertWithInt32IdentityAsync(new SubjectRecord
                    {
                        Name = user.Name,
                        Type = (byte)user.Type,
                        Description = null,
                        PasswordHash = null
                    }).ConfigureAwait(false);

                    idMap[user.Id] = newId;
                    if (user.Type == 1)
                    {
                        groups++;
                    }
                    else
                    {
                        users++;
                    }
                }

                foreach (var membership in AccessReader.ReadMemberships(systemMdb))
                {
                    await db.DataConnection.InsertWithInt32IdentityAsync(new GroupMembershipRecord
                    {
                        GroupId = idMap[membership.PrivilegeId],
                        SubjectId = idMap[membership.GranteeId]
                    }).ConfigureAwait(false);

                    memberships++;
                }
            }

            var tenantMigrator = new DbMigrator(master, workCatalog, Path.Combine(dataDir, workCatalog + ".mdf"), Path.Combine(dataDir, workCatalog + "_log.ldf"));
            tenantMigrator.Migrate();

            int accounts = 0, transactions = 0, deposits = 0, skippedTransactions = 0;
            int expenseTransactions = 0, profitTransactions = 0, currencyTransactions = 0, depositTransactions = 0, liabilityTransactions = 0, unclassifiedTransactions = 0;
            using (var db = new HbDbConnection(tenantCs))
            {
                var legacyAccounts = AccessReader.ReadAccounts(workMdb);
                var accountByCode = new Dictionary<string, LegacyAccount>(StringComparer.OrdinalIgnoreCase);
                foreach (var account in legacyAccounts)
                {
                    accountByCode[account.Code] = account;
                }

                var codeToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var existingCodes = new HashSet<string>(legacyAccounts.Select(a => a.Code), StringComparer.OrdinalIgnoreCase);
                foreach (var account in legacyAccounts)
                {
                    if (!account.IsGroup && string.Equals(account.Code, "1", StringComparison.OrdinalIgnoreCase))
                    {
                        int baseGroupId = await db.DataConnection.InsertWithInt32IdentityAsync(new AccountRecord
                        {
                            Code = "1",
                            Name = "Базовая валюта",
                            Description = string.Empty,
                            Kind = (byte)AccountKind.Group,
                            Domain = (byte)AccountDomain.Currency,
                            CurrencyCode = null
                        }).ConfigureAwait(false);
                        accounts++;

                        string baseCurrencyCode = NextBaseCurrencyCode(existingCodes);
                        int baseCurrencyId = await db.DataConnection.InsertWithInt32IdentityAsync(new AccountRecord
                        {
                            Code = baseCurrencyCode,
                            Name = account.Name,
                            Description = string.Empty,
                            Kind = (byte)AccountKind.Article,
                            Domain = (byte)AccountDomain.Currency,
                            ParentAccountId = baseGroupId,
                            CurrencyCode = ResolveCurrencyCode(account.Code, account.Name, false)
                        }).ConfigureAwait(false);
                        accounts++;
                        existingCodes.Add(baseCurrencyCode);
                        codeToId[account.Code] = baseCurrencyId;
                        Console.WriteLine("Base currency account '" + account.Code + "' imported as group '1' + " + baseCurrencyCode);
                        continue;
                    }

                    int newId = await db.DataConnection.InsertWithInt32IdentityAsync(new AccountRecord
                    {
                        Code = account.Code,
                        Name = account.Name,
                        Description = string.Empty,
                        Kind = (byte)(account.IsGroup ? AccountKind.Group : AccountKind.Article),
                        Domain = (byte)ResolveAccountDomain(account.Code),
                        CurrencyCode = ResolveCurrencyCode(account.Code, account.Name, account.IsGroup)
                    }).ConfigureAwait(false);

                    codeToId[account.Code] = newId;
                    accounts++;
                }

                foreach (var account in legacyAccounts)
                {
                    string? parentCode = ResolveParentCode(account.Code, existingCodes);
                    if (parentCode is null || !codeToId.TryGetValue(parentCode, out int parentId))
                    {
                        continue;
                    }

                    int accountId = codeToId[account.Code];
                    await db.DataConnection.GetTable<AccountRecord>()
                        .Where(r => r.Id == accountId)
                        .Set(r => r.ParentAccountId, parentId)
                        .UpdateAsync()
                        .ConfigureAwait(false);
                }

                var legacyTransactions = AccessReader.ReadTransactions(workMdb);
                var bridgeGroups = legacyTransactions
                    .Where(t => IsBridgeAccount(t.Debit) || IsBridgeAccount(t.Credit))
                    .GroupBy(t => (t.Date, t.Quantity))
                    .ToList();

                foreach (var group in bridgeGroups)
                {
                    var rows = group.ToList();
                    var outRow = rows.Count == 2 ? rows.SingleOrDefault(r => !IsBridgeAccount(r.Debit) && IsBridgeAccount(r.Credit)) : null;
                    var inRow = rows.Count == 2 ? rows.SingleOrDefault(r => IsBridgeAccount(r.Debit) && !IsBridgeAccount(r.Credit)) : null;
                    if (outRow is null || inRow is null
                        || !codeToId.TryGetValue(outRow.Debit, out int debitId)
                        || !codeToId.TryGetValue(inRow.Credit, out int creditId))
                    {
                        skippedTransactions += rows.Count;
                        continue;
                    }

                    string fromCode = outRow.Debit;
                    string toCode = inRow.Credit;
                    OperationKind kind;
                    decimal amount;
                    decimal quantity;
                    if (IsBaseCurrencyAccount(fromCode) && IsForeignCurrencyAccount(toCode))
                    {
                        kind = OperationKind.Purchase;
                        amount = outRow.Amount;
                        quantity = inRow.Amount;
                    }
                    else if (IsForeignCurrencyAccount(fromCode) && IsBaseCurrencyAccount(toCode))
                    {
                        kind = OperationKind.Sale;
                        amount = inRow.Amount;
                        quantity = outRow.Amount;
                    }
                    else if (IsForeignCurrencyAccount(fromCode) && IsForeignCurrencyAccount(toCode))
                    {
                        kind = OperationKind.Conversion;
                        amount = outRow.Amount;
                        quantity = inRow.Amount;
                    }
                    else
                    {
                        skippedTransactions += rows.Count;
                        continue;
                    }

                    await db.DataConnection.InsertWithInt64IdentityAsync(new TransactionRecord
                    {
                        Date = outRow.Date,
                        DebitAccountId = debitId,
                        CreditAccountId = creditId,
                        Amount = amount,
                        Quantity = quantity,
                        Comment = null,
                        OperationKind = (byte)kind
                    }).ConfigureAwait(false);

                    transactions++;
                    currencyTransactions++;
                }

                foreach (var transaction in legacyTransactions.Where(t => !IsBridgeAccount(t.Debit) && !IsBridgeAccount(t.Credit)))
                {
                    if (!codeToId.TryGetValue(transaction.Debit, out var debitId) || !codeToId.TryGetValue(transaction.Credit, out var creditId))
                    {
                        skippedTransactions++;
                        continue;
                    }

                    var (kind, counterparty) = ClassifyTransaction(transaction.Debit, transaction.Credit, accountByCode);
                    await db.DataConnection.InsertWithInt64IdentityAsync(new TransactionRecord
                    {
                        Date = transaction.Date,
                        DebitAccountId = debitId,
                        CreditAccountId = creditId,
                        Amount = transaction.Amount,
                        Quantity = transaction.Quantity,
                        Comment = null,
                        OperationKind = (byte)kind,
                        CounterpartyName = counterparty
                    }).ConfigureAwait(false);

                    transactions++;
                    switch (kind)
                    {
                        case OperationKind.Purchase or OperationKind.Sale or OperationKind.Conversion or OperationKind.Denomination:
                            currencyTransactions++;
                            break;
                        case OperationKind.DepositTopUp or OperationKind.DepositInterest or OperationKind.DepositWithdrawal:
                            depositTransactions++;
                            break;
                        case OperationKind.Payable or OperationKind.PayableRepayment or OperationKind.Receivable or OperationKind.ReceivableRepayment:
                            liabilityTransactions++;
                            break;
                        default:
                            if (ResolveAccountDomain(transaction.Credit) == AccountDomain.Expense)
                            {
                                expenseTransactions++;
                            }
                            else if (ResolveAccountDomain(transaction.Debit) == AccountDomain.Profit)
                            {
                                profitTransactions++;
                            }
                            else
                            {
                                unclassifiedTransactions++;
                            }
                            break;
                    }
                }

                foreach (var profit in AccessReader.ReadDepositProfits(workMdb))
                {
                    if (!codeToId.TryGetValue(profit.DepositId, out var depositId) || !codeToId.TryGetValue(profit.CurrencyId, out var currencyId))
                    {
                        continue;
                    }

                    await db.DataConnection.InsertWithInt64IdentityAsync(new DepositProfitRecord
                    {
                        Date = profit.Date,
                        DepositAccountId = depositId,
                        CurrencyAccountId = currencyId,
                        Amount = profit.Amount
                    }).ConfigureAwait(false);

                    string? depositName = accountByCode.TryGetValue(profit.DepositId, out var depositAccount) ? depositAccount.Name : null;
                    await db.DataConnection.InsertWithInt64IdentityAsync(new TransactionRecord
                    {
                        Date = profit.Date,
                        DebitAccountId = currencyId,
                        CreditAccountId = depositId,
                        Amount = profit.Amount,
                        Quantity = 1m,
                        Comment = null,
                        OperationKind = (byte)OperationKind.DepositInterest,
                        CounterpartyName = depositName
                    }).ConfigureAwait(false);

                    deposits++;
                    depositTransactions++;
                    transactions++;
                }
            }

            using (var db = new HbDbConnection(systemCs))
            {
                await db.DataConnection.InsertWithInt32IdentityAsync(new TablespaceRecord
                {
                    Name = workName,
                    ConnectionString = tenantCs
                }).ConfigureAwait(false);
            }

            Console.WriteLine("=== ETL summary ===");
            Console.WriteLine("Subjects: " + users + " users, " + groups + " groups");
            Console.WriteLine("GroupMemberships: " + memberships);
            Console.WriteLine("Tablespaces: 1 (" + workName + " -> " + workCatalog + ")");
            Console.WriteLine("Accounts: " + accounts);
            Console.WriteLine("Transactions: " + transactions + (skippedTransactions > 0 ? " (skipped " + skippedTransactions + ")" : string.Empty));
            Console.WriteLine("  expenses=" + expenseTransactions + ", profits=" + profitTransactions + ", currency=" + currencyTransactions + ", deposits=" + depositTransactions + ", liabilities=" + liabilityTransactions + ", unclassified=" + unclassifiedTransactions);
            Console.WriteLine("DepositProfits: " + deposits);

            using (var db = new HbDbConnection(systemCs))
            {
                int subjects = await db.GetTable<SubjectRecord>().CountAsync().ConfigureAwait(false);
                Console.WriteLine("Verify " + systemDb + ".Subjects: " + subjects);
            }

            using (var db = new HbDbConnection(tenantCs))
            {
                int accountCount = await db.GetTable<AccountRecord>().CountAsync().ConfigureAwait(false);
                int transactionCount = await db.GetTable<TransactionRecord>().CountAsync().ConfigureAwait(false);
                int depositCount = await db.GetTable<DepositProfitRecord>().CountAsync().ConfigureAwait(false);
                Console.WriteLine("Verify " + workCatalog + ": accounts=" + accountCount + ", transactions=" + transactionCount + ", deposits=" + depositCount);

                var currencyDistribution = await db.GetTable<AccountRecord>().ToListAsync().ConfigureAwait(false);
                foreach (var group in currencyDistribution.GroupBy(a => a.CurrencyCode).OrderBy(g => g.Key))
                {
                    Console.WriteLine("  " + (group.Key ?? "<null>") + ": " + group.Count());
                }
            }

            Console.WriteLine("DONE");
            return 0;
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

        private static string? ResolveCurrencyCode(string code, string name, bool isGroup)
        {
            if (isGroup)
            {
                return null;
            }

            if (IsBaseCurrencyAccount(code))
            {
                return ResolveCurrencyName(name) ?? "BYR";
            }

            if (IsForeignCurrencyAccount(code))
            {
                return ResolveCurrencyName(name);
            }

            return ResolveCurrencyName(name) ?? "BYR";
        }

        private static string? ResolveCurrencyName(string name)
        {
            var trimmed = name.Trim();
            var upper = trimmed.ToUpperInvariant();
            if (upper.Length == 3 && upper.All(c => c >= 'A' && c <= 'Z'))
            {
                return upper;
            }

            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Доллар США"] = "USD",
                ["Евро"] = "EUR",
                ["Российский рубль"] = "RUB",
                ["Украинская гривна"] = "UAH",
                ["Злотый"] = "PLN",
                ["Фунт стерлингов"] = "GBP",
                ["Китайский юань"] = "CNY",
                ["Тенге"] = "KZT",
                ["Доллар"] = "USD",
                ["Гривна"] = "UAH",
                ["Белорусский рубль"] = "BYN"
            };

            return known.TryGetValue(trimmed, out var iso) ? iso : null;
        }

        private static string NextBaseCurrencyCode(ISet<string> existingCodes)
        {
            int suffix = 1;
            while (existingCodes.Contains("1." + suffix))
            {
                suffix++;
            }

            return "1." + suffix;
        }

        private static AccountDomain ResolveAccountDomain(string code)
        {
            if (IsBaseCurrencyAccount(code) || IsForeignCurrencyAccount(code) || IsUnderPrefix(code, "2"))
            {
                return AccountDomain.Currency;
            }

            if (IsUnderPrefix(code, "20"))
            {
                return AccountDomain.Expense;
            }

            if (IsUnderPrefix(code, "30"))
            {
                return AccountDomain.Profit;
            }

            if (IsUnderPrefix(code, "3"))
            {
                return AccountDomain.Deposit;
            }

            if (IsUnderPrefix(code, "6") || IsUnderPrefix(code, "7"))
            {
                return AccountDomain.Liability;
            }

            return AccountDomain.None;
        }

        private static string? ResolveParentCode(string code, ISet<string> existingCodes)
        {
            int dot = code.LastIndexOf('.');
            while (dot > 0)
            {
                string candidate = code[..dot];
                if (existingCodes.Contains(candidate))
                {
                    return candidate;
                }

                dot = candidate.LastIndexOf('.');
            }

            return null;
        }

        private static (OperationKind Kind, string? CounterpartyName) ClassifyTransaction(
            string debitCode,
            string creditCode,
            IReadOnlyDictionary<string, LegacyAccount> accounts)
        {
            bool debitCurrency = IsBaseCurrencyAccount(debitCode) || IsForeignCurrencyAccount(debitCode);
            bool creditCurrency = IsBaseCurrencyAccount(creditCode) || IsForeignCurrencyAccount(creditCode);

            if (IsDepositArticle(creditCode) && debitCurrency)
            {
                return (OperationKind.DepositTopUp, AccountName(accounts, creditCode));
            }

            if (IsDepositArticle(debitCode) && creditCurrency)
            {
                return (OperationKind.DepositWithdrawal, AccountName(accounts, debitCode));
            }

            if (IsArticleUnder(debitCode, "6") && creditCurrency)
            {
                return (OperationKind.ReceivableRepayment, AccountName(accounts, debitCode));
            }

            if (IsArticleUnder(creditCode, "6") && debitCurrency)
            {
                return (OperationKind.Receivable, AccountName(accounts, creditCode));
            }

            if (IsArticleUnder(debitCode, "7") && creditCurrency)
            {
                return (OperationKind.Payable, AccountName(accounts, debitCode));
            }

            if (IsArticleUnder(creditCode, "7") && debitCurrency)
            {
                return (OperationKind.PayableRepayment, AccountName(accounts, creditCode));
            }

            return (OperationKind.None, null);
        }

        private static string? AccountName(IReadOnlyDictionary<string, LegacyAccount> accounts, string code)
            => accounts.TryGetValue(code, out var account) ? account.Name : null;

        private static bool IsDepositArticle(string code) => IsArticleUnder(code, "3");

        private static bool IsBridgeAccount(string code) => IsUnderPrefix(code, "5");

        private static bool IsBaseCurrencyAccount(string code) => IsUnderPrefix(code, "1");

        private static bool IsForeignCurrencyAccount(string code) => IsArticleUnder(code, "2");

        private static bool IsArticleUnder(string code, string prefix) => code.StartsWith(prefix + ".", StringComparison.Ordinal);

        private static bool IsUnderPrefix(string code, string prefix)
            => string.Equals(code, prefix, StringComparison.Ordinal) || IsArticleUnder(code, prefix);
    }
}
