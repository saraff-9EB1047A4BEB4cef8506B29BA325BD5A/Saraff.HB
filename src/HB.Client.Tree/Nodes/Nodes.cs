using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Contracts;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Nodes
{
    public sealed class RootNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.App;

        public override string Name => HbText.Format(HbKeys.Tree.Node.RootTitle, Context?.UserName ?? string.Empty);

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var list = new List<IHbTreeNode> { Child(new TablespacesNode()) };
            if (Context?.IsRoot == true)
            {
                list.Add(Child(new AdminNode()));
            }

            list.Add(Child(new CurrenciesNode()));
            return list;
        }
    }

    public sealed class TablespacesNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.Databases;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Tablespaces);

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            return (Context?.Tablespaces ?? Array.Empty<string>())
                .Select(t => Child(new TablespaceNode(t)))
                .ToList();
        }
    }

    public sealed class TablespaceNode : HbTreeNode
    {
        private readonly string _tablespace;

        public TablespaceNode(string tablespace)
        {
            _tablespace = tablespace;
        }

        public override string ImageKey => HbIcons.Tablespace;

        public override string Name => _tablespace;

        public string TablespaceName => _tablespace;

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => Context?.IsRoot == true
            ? new HbTreeNodeCommand[] { new DeleteTablespaceCommand() }
            : Array.Empty<HbTreeNodeCommand>();

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            return new IHbTreeNode[]
            {
                Child(new ExpensesNode(_tablespace)),
                Child(new ProfitsNode(_tablespace)),
                Child(new CurrencyOperationsNode(_tablespace)),
                Child(new DepositsNode(_tablespace)),
                Child(new LiabilitiesNode(_tablespace)),
                Child(new ReportsNode(_tablespace)),
                Child(new OlapReportsNode(_tablespace)),
                Child(new BalancesNode(_tablespace))
            };
        }
    }

    public abstract class TablespaceChildNode : HbTreeNode
    {
        protected readonly string Tablespace;

        protected TablespaceChildNode(string tablespace)
        {
            Tablespace = tablespace;
        }

        public IHbSession Session => Context?.GetSession(Tablespace)
            ?? throw new InvalidOperationException(HbText.Get(HbKeys.Errors.SessionContextMissing));

        public string TablespaceName => Tablespace;
    }

    public readonly record struct BranchOp(Transaction Tx, string Name, string Value, decimal Amount, string KindIcon, string? Comment, AccountDomain EditableDomain = AccountDomain.None);

    public abstract class OperationsBranchNode : TablespaceChildNode
    {
        protected OperationsBranchNode(string tablespace) : base(tablespace)
        {
        }

        protected abstract string BranchName { get; }

        protected abstract string BranchIcon { get; }

        protected virtual bool HasDateLevel => true;

        protected virtual HbTreeNodeCommand? AddCommand => null;

        protected virtual AccountDomain? PropertiesDomain => null;

        protected abstract IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts);

        protected virtual IEnumerable<HbTreeNodeCommand> ExtraCommands => Array.Empty<HbTreeNodeCommand>();

        protected static string FormatValue(decimal amount, string? currencyCode)
            => string.IsNullOrEmpty(currencyCode) ? amount.ToString("0.##") : $"{amount.ToString("0.##")} {currencyCode}";

        public override string Name => BranchName;

        public override string ImageKey => BranchIcon;

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands
        {
            get
            {
                var list = new List<HbTreeNodeCommand> { new RefreshCommand() };
                if (AddCommand is { } add)
                {
                    list.Add(add);
                }
                list.AddRange(ExtraCommands);
                if (PropertiesDomain is { } domain)
                {
                    list.Add(new OpenPropertiesCommand(BranchName, domain));
                }
                return list;
            }
        }

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var transactions = Session.GetService<ITransactionsService>().GetTransactionsAsync().GetAwaiter().GetResult();
            var accounts = Session.GetService<IAccountsService>().GetAccountsAsync().GetAwaiter().GetResult();
            var operations = Resolve(transactions, accounts).ToList();
            var months = operations
                .GroupBy(o => (o.Tx.Date.Year, o.Tx.Date.Month))
                .Select(g => (g.Key.Year, g.Key.Month, Operations: (IReadOnlyList<BranchOp>)g.ToList()))
                .ToList();

            var today = DateTime.Today;
            var currentMonth = today.Year * 12 + today.Month - 1;
            var recentFrom = currentMonth - 11;
            bool IsRecent(int year, int month)
            {
                var index = year * 12 + month - 1;
                return index >= recentFrom && index <= currentMonth;
            }

            var result = new List<IHbTreeNode>();
            result.AddRange(months
                .Where(m => IsRecent(m.Year, m.Month))
                .OrderByDescending(m => m.Year)
                .ThenByDescending(m => m.Month)
                .Select(m => Child(CreateMonthNode(m.Year, m.Month, m.Operations))));

            foreach (var yearGroup in months
                .Where(m => !IsRecent(m.Year, m.Month))
                .GroupBy(m => m.Year)
                .OrderByDescending(g => g.Key))
            {
                var yearMonths = yearGroup
                    .OrderByDescending(m => m.Month)
                    .Select(m => (OperationsMonthNode)Child(CreateMonthNode(m.Year, m.Month, m.Operations)))
                    .ToList();
                result.Add(Child(new OperationsYearNode(Tablespace, yearGroup.Key, yearMonths)));
            }

            return result;
        }

        private OperationsMonthNode CreateMonthNode(int year, int month, IReadOnlyList<BranchOp> operations)
            => new(Tablespace, year, month, operations, HasDateLevel, AddCommand);
    }

    public sealed class OperationsYearNode : TablespaceChildNode
    {
        private readonly int _year;
        private readonly IReadOnlyList<OperationsMonthNode> _months;

        public OperationsYearNode(string tablespace, int year, IReadOnlyList<OperationsMonthNode> months) : base(tablespace)
        {
            _year = year;
            _months = months;
        }

        public int Year => _year;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[] { new RefreshCommand() };

        public override string ImageKey => HbIcons.Year;

        public override string Name => $"{_year:D4}";

        public override string? Value => null;

        public override bool HasChilds => _months.Count > 0;

        public override IEnumerable<IHbTreeNode> GetChildren() => _months;
    }

    public sealed class ExpensesNode : OperationsBranchNode
    {
        public ExpensesNode(string tablespace) : base(tablespace)
        {
        }

        protected override string BranchName => HbText.Get(HbKeys.Tree.Node.Expenses);

        protected override string BranchIcon => HbIcons.Expenses;

        protected override HbTreeNodeCommand AddCommand => new AddExpenseCommand();

        protected override AccountDomain? PropertiesDomain => AccountDomain.Expense;

        protected override IEnumerable<HbTreeNodeCommand> ExtraCommands => new HbTreeNodeCommand[] { new AddAccountGroupCommand() };

        protected override IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts)
        {
            var map = accounts.ToDictionary(a => a.Id);
            return transactions
                .Where(t => t.OperationKind == OperationKind.None)
                .Where(t => map.TryGetValue(t.CreditAccountId, out var a) && a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article)
                .Select(t =>
                {
                    var article = map[t.CreditAccountId];
                    string? group = article.ParentAccountId is int pid && map.TryGetValue(pid, out var g) ? g.Name : null;
                    return new BranchOp(t, article.Name, FormatValue(t.Amount, map[t.DebitAccountId].CurrencyCode), t.Amount, HbIcons.ExpenseItem, group, AccountDomain.Expense);
                });
        }
    }

    public sealed class ProfitsNode : OperationsBranchNode
    {
        public ProfitsNode(string tablespace) : base(tablespace)
        {
        }

        protected override string BranchName => HbText.Get(HbKeys.Tree.Node.Profits);

        protected override string BranchIcon => HbIcons.Profits;

        protected override bool HasDateLevel => false;

        protected override HbTreeNodeCommand AddCommand => new AddProfitCommand();

        protected override AccountDomain? PropertiesDomain => AccountDomain.Profit;

        protected override IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts)
        {
            var map = accounts.ToDictionary(a => a.Id);
            return transactions
                .Where(t => t.OperationKind == OperationKind.None)
                .Where(t => map.TryGetValue(t.DebitAccountId, out var a) && a.Domain == AccountDomain.Profit)
                .Select(t => new BranchOp(t, t.Date.ToString("yyyy-MM-dd"), FormatValue(t.Amount, map[t.CreditAccountId].CurrencyCode), t.Amount, HbIcons.ProfitItem, map[t.DebitAccountId].Name, AccountDomain.Profit));
        }
    }

    public sealed class CurrencyOperationsNode : OperationsBranchNode
    {
        public CurrencyOperationsNode(string tablespace) : base(tablespace)
        {
        }

        protected override string BranchName => HbText.Get(HbKeys.Tree.Node.CurrencyOperations);

        protected override string BranchIcon => HbIcons.CurrencyOps;

        protected override HbTreeNodeCommand AddCommand => new AddCurrencyOperationCommand();

        protected override AccountDomain? PropertiesDomain => AccountDomain.Currency;

        protected override IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts)
        {
            var map = accounts.ToDictionary(a => a.Id);
            foreach (var tx in transactions.Where(t => t.OperationKind is OperationKind.Purchase or OperationKind.Sale or OperationKind.Conversion or OperationKind.Denomination))
            {
                var (from, to) = tx.GetAccountAmounts();
                var sourceCode = map.GetValueOrDefault(tx.DebitAccountId)?.CurrencyCode;
                var destinationCode = map.GetValueOrDefault(tx.CreditAccountId)?.CurrencyCode;
                var kind = tx.OperationKind switch
                {
                    OperationKind.Purchase => HbText.Get(HbKeys.Tree.Node.Purchase),
                    OperationKind.Sale => HbText.Get(HbKeys.Tree.Node.Sale),
                    OperationKind.Denomination => HbText.Get(HbKeys.Tree.Node.Denomination),
                    _ => HbText.Get(HbKeys.Tree.Node.Conversion)
                };
                yield return new BranchOp(tx, kind, $"{from:0.####} {sourceCode} → {to:0.####} {destinationCode}",
                    tx.Amount, HbIcons.For(tx.OperationKind), tx.Comment, AccountDomain.Currency);
            }
        }
    }

    public sealed class DepositsNode : OperationsBranchNode
    {
        public DepositsNode(string tablespace) : base(tablespace)
        {
        }

        protected override string BranchName => HbText.Get(HbKeys.Tree.Node.Deposits);

        protected override string BranchIcon => HbIcons.Deposits;

        protected override HbTreeNodeCommand AddCommand => new AddDepositOperationCommand();

        protected override AccountDomain? PropertiesDomain => AccountDomain.Deposit;

        protected override IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts)
        {
            var map = accounts.ToDictionary(a => a.Id);
            foreach (var tx in transactions.Where(t => DepositDraft.IsDepositOperation(t.OperationKind)))
            {
                var (depositId, currencyId) = DepositDraft.GetAccountIds(tx);
                var deposit = map.GetValueOrDefault(depositId);
                var currency = map.GetValueOrDefault(currencyId);
                yield return new BranchOp(tx,
                    deposit?.Domain == AccountDomain.Deposit ? deposit.Name : tx.CounterpartyName ?? HbText.Get(HbKeys.Tree.Node.Deposit),
                    $"{tx.Amount:0.####} {currency?.CurrencyCode}".TrimEnd(), tx.Amount, HbIcons.For(tx.OperationKind),
                    DepositDraft.GetLabel(tx.OperationKind), AccountDomain.Deposit);
            }
        }
    }

    public sealed class LiabilitiesNode : OperationsBranchNode
    {
        public LiabilitiesNode(string tablespace) : base(tablespace)
        {
        }

        protected override string BranchName => HbText.Get(HbKeys.Tree.Node.Liabilities);

        protected override string BranchIcon => HbIcons.Liabilities;

        protected override HbTreeNodeCommand AddCommand => new AddLiabilityOperationCommand();

        protected override AccountDomain? PropertiesDomain => AccountDomain.Liability;

        protected override IEnumerable<BranchOp> Resolve(IReadOnlyList<Transaction> transactions, IReadOnlyList<Account> accounts)
        {
            var map = accounts.ToDictionary(a => a.Id);
            foreach (var tx in transactions.Where(t => LiabilityDraft.IsLiabilityOperation(t.OperationKind)))
            {
                var (counterpartyId, currencyId) = LiabilityDraft.GetAccountIds(tx);
                var counterparty = map.GetValueOrDefault(counterpartyId);
                var currency = map.GetValueOrDefault(currencyId);
                yield return new BranchOp(tx,
                    counterparty is not null && LiabilityDraft.IsCounterparty(counterparty, tx.OperationKind)
                        ? counterparty.Name : tx.CounterpartyName ?? HbText.Get(HbKeys.Tree.Node.Counterparty),
                    $"{tx.Amount:0.####} {currency?.CurrencyCode}".TrimEnd(), tx.Amount, HbIcons.For(tx.OperationKind),
                    LiabilityDraft.GetLabel(tx.OperationKind), AccountDomain.Liability);
            }
        }
    }

    public sealed class OperationsMonthNode : TablespaceChildNode
    {
        private readonly int _year;
        private readonly int _month;
        private readonly IReadOnlyList<BranchOp> _operations;
        private readonly bool _hasDateLevel;
        private readonly HbTreeNodeCommand? _addCommand;

        public OperationsMonthNode(string tablespace, int year, int month, IReadOnlyList<BranchOp> operations, bool hasDateLevel, HbTreeNodeCommand? addCommand) : base(tablespace)
        {
            _year = year;
            _month = month;
            _operations = operations;
            _hasDateLevel = hasDateLevel;
            _addCommand = addCommand;
        }

        public int Year => _year;

        public int Month => _month;

        internal bool HasDateLevel => _hasDateLevel;

        public override IEnumerable<HbTreeNodeCommand> Commands => _addCommand is null
            ? new HbTreeNodeCommand[] { new RefreshCommand() }
            : new HbTreeNodeCommand[] { _addCommand, new RefreshCommand() };

        public override string ImageKey => HbIcons.Month;

        public override string Name => $"{_year:D4}-{_month:D2}";

        public override string? Value => null;

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            if (_hasDateLevel)
            {
                return _operations
                    .GroupBy(o => o.Tx.Date.Date)
                    .OrderByDescending(g => g.Key)
                    .Select(g => Child(new OperationsDateNode(Tablespace, g.Key, g.ToList(), _addCommand)))
                    .ToList();
            }

            return _operations
                .OrderByDescending(o => o.Tx.Date)
                .ThenByDescending(o => o.Tx.Id)
                .Select(o => Child(new OperationNode(Tablespace, o)))
                .ToList();
        }
    }

    public sealed class OperationsDateNode : TablespaceChildNode
    {
        private readonly DateTime _date;
        private readonly IReadOnlyList<BranchOp> _operations;
        private readonly HbTreeNodeCommand? _addCommand;

        public OperationsDateNode(string tablespace, DateTime date, IReadOnlyList<BranchOp> operations, HbTreeNodeCommand? addCommand) : base(tablespace)
        {
            _date = date;
            _operations = operations;
            _addCommand = addCommand;
        }

        public DateTime Date => _date;

        public override IEnumerable<HbTreeNodeCommand> Commands => _addCommand is null
            ? new HbTreeNodeCommand[] { new RefreshCommand() }
            : new HbTreeNodeCommand[] { _addCommand, new RefreshCommand() };

        public override string ImageKey => HbIcons.Date;

        public override string Name => _date.ToString("yyyy-MM-dd");

        public override string? Value => null;

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            return _operations
                .OrderByDescending(o => o.Tx.Id)
                .Select(o => Child(new OperationNode(Tablespace, o)))
                .ToList();
        }
    }

    public sealed class OperationNode : TablespaceChildNode
    {
        private readonly BranchOp _operation;

        public OperationNode(string tablespace, BranchOp operation) : base(tablespace)
        {
            _operation = operation;
        }

        public Transaction Transaction => _operation.Tx;

        public override IEnumerable<HbTreeNodeCommand> Commands => _operation.EditableDomain switch
        {
            AccountDomain.Expense => new HbTreeNodeCommand[] { new EditExpenseCommand(), new DeleteExpenseCommand() },
            AccountDomain.Profit => new HbTreeNodeCommand[] { new EditProfitCommand(), new DeleteProfitCommand() },
            AccountDomain.Currency => new HbTreeNodeCommand[] { new EditCurrencyOperationCommand(), new DeleteCurrencyOperationCommand() },
            AccountDomain.Deposit => new HbTreeNodeCommand[] { new EditDepositOperationCommand(), new DeleteDepositOperationCommand() },
            AccountDomain.Liability => new HbTreeNodeCommand[] { new EditLiabilityOperationCommand(), new DeleteLiabilityOperationCommand() },
            _ => Array.Empty<HbTreeNodeCommand>()
        };

        public override string ImageKey => HbIcons.Operation;

        public override string? ValueImageKey => _operation.KindIcon;

        public override string Name => _operation.Name;

        public override string? Value => _operation.Value;

        public override string? Comment => _operation.Comment;
    }

    public sealed class ReportsNode : TablespaceChildNode
    {
        private HbPeriod _period = new();

        public ReportsNode(string tablespace) : base(tablespace)
        {
        }

        public HbPeriod Period
        {
            get => _period;
            set => _period = value;
        }

        public override string ImageKey => HbIcons.Reports;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Reports);

        public override string? Value => _period.ToString();

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new PeriodCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var (from, to) = _period.Resolve();
            using var reporter = Session.GetService<IHbReportProvider>().GetReporter(from, to);
            return reporter.GetReportNodes(null)
                .Select(r => Child(new ReportItemNode(Tablespace, (from, to), r)))
                .ToList();
        }
    }

    public sealed class ReportItemNode : TablespaceChildNode
    {
        private readonly (DateTime From, DateTime To) _dates;
        private readonly ReportNodeDto _row;

        public ReportItemNode(string tablespace, (DateTime From, DateTime To) dates, ReportNodeDto row) : base(tablespace)
        {
            _dates = dates;
            _row = row;
        }

        public override string ImageKey => HbIcons.ReportItem;

        public override string Name => _row.Name;

        public override string? Value => _row.Sum?.ToString("N2");

        public override bool HasChilds => _row.HasChildren;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            using var reporter = Session.GetService<IHbReportProvider>().GetReporter(_dates.From, _dates.To);
            return reporter.GetReportNodes(_row.Path)
                .Select(n => Child(new ReportItemNode(Tablespace, _dates, n)))
                .ToList();
        }
    }

    public sealed class OlapReportsNode : TablespaceChildNode
    {
        private HbPeriod _period = new();
        public HbOlapDetailLevel DetailLevel { get; set; } = HbOlapDetailLevel.Month;

        public OlapReportsNode(string tablespace) : base(tablespace)
        {
        }

        public HbPeriod Period
        {
            get => _period;
            set => _period = value;
        }

        public override string ImageKey => HbIcons.Olap;

        public override string Name => HbText.Get(HbKeys.Tree.Node.OlapReports);

        public override string? Value => $"{_period}, {OlapDetailCommand.Label(DetailLevel)}";

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new PeriodCommand(),
            new OlapDetailCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var (from, to) = _period.Resolve();
            var reports = Session.GetService<IHbOlapReportProvider>().GetOlapReports(DetailLevel, from, to);
            return reports.Select(r => Child(new OlapReportNode(r))).ToList();
        }
    }

    public sealed class OlapReportNode : HbTreeNode, IDisposable
    {
        private readonly IHbOlapReport _report;
        public OlapReportNode(IHbOlapReport report)
        {
            _report = report;
        }

        public override string ImageKey => HbIcons.Olap;
        public override string Name => _report.DimensionName;
        public override string? Value => string.Join(", ", _report.ColumnFields);
        public override IEnumerable<HbTreeNodeCommand> Commands => [new OpenOlapCommand()];
        public void Dispose() => _report.Dispose();

        public override void Invoke()
        {
            try
            {
                OlapExcel.Open(_report);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class BalancesNode : TablespaceChildNode
    {
        public BalancesNode(string tablespace) : base(tablespace)
        {
        }

        public override string ImageKey => HbIcons.Balances;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Balances);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var balances = Session.GetService(typeof(ICurrencyBalanceService)) is ICurrencyBalanceService balanceService
                ? balanceService.GetBalancesAsync(DateTime.Today).GetAwaiter().GetResult()
                : Array.Empty<CurrencyBalance>();

            var activeBase = Session.GetService(typeof(IBaseCurrencyService)) is IBaseCurrencyService baseService
                ? baseService.GetActiveBaseCurrencyAsync().GetAwaiter().GetResult()
                : null;

            return balances
                .OrderByDescending(b => string.Equals(b.Currency, activeBase, StringComparison.OrdinalIgnoreCase))
                .ThenBy(b => b.Currency, StringComparer.OrdinalIgnoreCase)
                .Select(b => Child(new BalanceNode(b.Currency, b.Amount)))
                .ToList();
        }
    }

    public sealed class BalanceNode : HbTreeNode
    {
        private readonly string _currency;
        private readonly decimal _amount;

        public BalanceNode(string currency, decimal amount)
        {
            _currency = currency;
            _amount = amount;
        }

        public string Currency => _currency;

        public decimal Amount => _amount;

        public override string ImageKey => HbIcons.Rate;

        public override string Name => _currency;

        public override string? Value => _amount.ToString("0.####");

        public override string? Comment => HbText.Get(HbKeys.Tree.Node.BalanceComment);
    }

    public sealed class CurrenciesNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.Currencies;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Currencies);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var catalog = CurrencySettingsHelper.Catalog(Context);
            if (catalog is null)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.ProvidersUnavailable))) };
            }

            var settings = CurrencySettingsHelper.SettingsService(Context)?.Load() ?? new CurrencySettings();
            return CurrencySettingsHelper.EnabledProviders(catalog, settings)
                .Select(p => Child(new CurrencyProviderNode(p, settings)))
                .ToList();
        }
    }

    public sealed class CurrencyProviderNode : HbTreeNode
    {
        private readonly ICurrencyRatesProvider _provider;
        private readonly CurrencySettings _settings;

        public CurrencyProviderNode(ICurrencyRatesProvider provider, CurrencySettings settings)
        {
            _provider = provider;
            _settings = settings;
        }

        public override string ImageKey => HbIcons.Provider;

        public override string Name => _provider.Name;

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            try
            {
                var currencies = _provider.GetCurrenciesAsync().GetAwaiter().GetResult();
                var rates = _provider.GetRatesAsync(DateTime.Today).GetAwaiter().GetResult();
                var rateMap = rates.ToDictionary(r => r.CurrencyId);
                var byAbbreviation = currencies
                    .GroupBy(c => c.Abbreviation, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                var selectedCodes = CurrencySettingsHelper.EnabledCurrencies(_provider, _settings);

                var result = new List<IHbTreeNode>();
                foreach (var code in selectedCodes)
                {
                    if (!byAbbreviation.TryGetValue(code, out var currency))
                    {
                        continue;
                    }

                    var rate = rateMap.GetValueOrDefault(currency.Id);
                    result.Add(Child(new CurrencyNode(currency.Abbreviation, currency.Name, currency.Scale, rate)));
                }

                return result;
            }
            catch (Exception ex)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Format(HbKeys.Tree.Node.ErrorPrefix, ex.Message))) };
            }
        }
    }

    public sealed class CurrencyNode : HbTreeNode
    {
        private readonly string _abbreviation;
        private readonly string _name;
        private readonly int _scale;
        private readonly CurrencyRate? _rate;

        public CurrencyNode(string abbreviation, string name, int scale, CurrencyRate? rate)
        {
            _abbreviation = abbreviation;
            _name = name;
            _scale = scale;
            _rate = rate;
        }

        public override string ImageKey => HbIcons.Rate;

        public override string Name => _abbreviation + " — " + _name;

        public override string? Value => _rate?.Rate.ToString("0.####");

        public override string? Comment => _rate is null ? null : HbText.Format(HbKeys.Tree.Node.RateComment, _scale, _rate.Date.ToString("yyyy-MM-dd"));
    }

    public sealed class AdminNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.Admin;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Administration);

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var admin = ResolveAdmin();

            if (admin is null)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.AdministrationUnavailable))) };
            }

            return new IHbTreeNode[]
            {
                Child(new AdminUsersNode(admin)),
                Child(new AdminGroupsNode(admin)),
                Child(new AdminTablespacesNode(admin)),
                Child(new AdminAclNode(admin)),
                Child(new CurrencyProvidersAdminNode()),
                Child(new BaseCurrencyAdminNode())
            };
        }

        private IHbAdminService? ResolveAdmin()
        {
            try
            {
                if (Context is { Tablespaces.Count: > 0 } context)
                {
                    if (context.GetSession(context.Tablespaces[0]).GetService(typeof(IHbAdminService)) is IHbAdminService sessionAdmin)
                    {
                        return sessionAdmin;
                    }
                }
            }
            catch
            {
            }

            try
            {
                return Context?.Factory.GetSystemService(typeof(IHbAdminService)) as IHbAdminService;
            }
            catch
            {
                return null;
            }
        }
    }

    public sealed class AdminUsersNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;

        public AdminUsersNode(IHbAdminService admin)
        {
            _admin = admin;
        }

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.User;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Users);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new CreateUserCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var users = _admin.GetUsersAsync().GetAwaiter().GetResult();
            var groups = _admin.GetGroupsAsync().GetAwaiter().GetResult();
            var memberships = _admin.GetMembershipsAsync().GetAwaiter().GetResult();
            var groupMap = groups.ToDictionary(g => g.Id, g => g.Name);
            return users
                .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
                .Select(u => Child(new AdminUserNode(
                    _admin,
                    u.Id,
                    u.Name,
                    AdminNodeHelpers.RolesOf(u, memberships, groupMap),
                    memberships.Where(m => m.SubjectId == u.Id).ToList())))
                .ToList();
        }
    }

    public sealed class AdminUserNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;
        private readonly int _id;
        private readonly string _name;
        private readonly string _roles;
        private readonly IReadOnlyList<AdminMembershipDto> _memberships;

        public AdminUserNode(IHbAdminService admin, int id, string name, string roles)
            : this(admin, id, name, roles, Array.Empty<AdminMembershipDto>())
        {
        }

        public AdminUserNode(IHbAdminService admin, int id, string name, string roles, IReadOnlyList<AdminMembershipDto> memberships)
        {
            _admin = admin;
            _id = id;
            _name = name;
            _roles = roles;
            _memberships = memberships;
        }

        public int SubjectId => _id;

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.User;

        public override string Name => _name;

        public override string? Value => string.IsNullOrEmpty(_roles) ? null : HbText.Format(HbKeys.Tree.Node.Roles, _roles);

        public override bool HasChilds => _memberships.Count > 0;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new AddUserToGroupCommand(),
            new ResetPasswordCommand(),
            new RemoveSubjectCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var groups = _admin.GetGroupsAsync().GetAwaiter().GetResult()
                .ToDictionary(g => g.Id, g => g.Name);
            return _memberships
                .OrderBy(m => groups.GetValueOrDefault(m.GroupId, "#" + m.GroupId), StringComparer.OrdinalIgnoreCase)
                .ThenBy(m => m.Id)
                .Select(m => Child(new AdminMembershipNode(
                    _admin,
                    m.Id,
                    m.GroupId,
                    m.SubjectId,
                    groups.GetValueOrDefault(m.GroupId, "#" + m.GroupId),
                    _name,
                    false,
                    true)))
                .ToList();
        }
    }

    public sealed class AdminGroupsNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;

        public AdminGroupsNode(IHbAdminService admin)
        {
            _admin = admin;
        }

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.Group;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Groups);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new CreateGroupCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var groups = _admin.GetGroupsAsync().GetAwaiter().GetResult();
            var users = _admin.GetUsersAsync().GetAwaiter().GetResult();
            var memberships = _admin.GetMembershipsAsync().GetAwaiter().GetResult();
            var subjectMap = users.Concat(groups).ToDictionary(s => s.Id, s => s.Name);
            return groups
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => Child(new AdminGroupNode(
                    _admin,
                    g.Id,
                    g.Name,
                    AdminNodeHelpers.MembersOf(g, memberships, subjectMap),
                    memberships.Where(m => m.GroupId == g.Id).ToList())))
                .ToList();
        }
    }

    public sealed class AdminGroupNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;
        private readonly int _id;
        private readonly string _name;
        private readonly string _members;
        private readonly IReadOnlyList<AdminMembershipDto> _memberships;

        public AdminGroupNode(IHbAdminService admin, int id, string name, string members)
            : this(admin, id, name, members, Array.Empty<AdminMembershipDto>())
        {
        }

        public AdminGroupNode(IHbAdminService admin, int id, string name, string members, IReadOnlyList<AdminMembershipDto> memberships)
        {
            _admin = admin;
            _id = id;
            _name = name;
            _members = members;
            _memberships = memberships;
        }

        public int SubjectId => _id;

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.Group;

        public override string Name => _name;

        public override string? Value => string.IsNullOrEmpty(_members) ? null : HbText.Format(HbKeys.Tree.Node.Members, _members);

        public override bool HasChilds => _memberships.Count > 0;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new AddGroupMemberCommand(),
            new RemoveSubjectCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var users = _admin.GetUsersAsync().GetAwaiter().GetResult();
            var groups = _admin.GetGroupsAsync().GetAwaiter().GetResult();
            var userMap = users.ToDictionary(u => u.Id, u => u.Name);
            var groupMap = groups.ToDictionary(g => g.Id, g => g.Name);
            var groupIds = groupMap.Keys.ToHashSet();
            return _memberships
                .Select(m => new
                {
                    Membership = m,
                    Subject = groupMap.TryGetValue(m.SubjectId, out var groupName)
                        ? groupName
                        : userMap.GetValueOrDefault(m.SubjectId, "#" + m.SubjectId),
                    IsGroup = groupIds.Contains(m.SubjectId)
                })
                .OrderBy(x => x.Subject, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Membership.Id)
                .Select(x => Child(new AdminMembershipNode(
                    _admin,
                    x.Membership.Id,
                    x.Membership.GroupId,
                    x.Membership.SubjectId,
                    _name,
                    x.Subject,
                    x.IsGroup,
                    false)))
                .ToList();
        }
    }

    public sealed class AdminMembershipNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;
        private readonly string _groupName;
        private readonly string _subjectName;
        private readonly bool _subjectIsGroup;
        private readonly bool _displayGroup;

        public AdminMembershipNode(
            IHbAdminService admin,
            int membershipId,
            int groupId,
            int subjectId,
            string groupName,
            string subjectName,
            bool subjectIsGroup,
            bool displayGroup)
        {
            _admin = admin;
            MembershipId = membershipId;
            GroupId = groupId;
            SubjectId = subjectId;
            _groupName = groupName;
            _subjectName = subjectName;
            _subjectIsGroup = subjectIsGroup;
            _displayGroup = displayGroup;
        }

        public IHbAdminService Admin => _admin;

        public int MembershipId { get; }

        public int GroupId { get; }

        public int SubjectId { get; }

        public string GroupName => _groupName;

        public string SubjectName => _subjectName;

        public bool SubjectIsGroup => _subjectIsGroup;

        public override string ImageKey => _displayGroup || _subjectIsGroup ? HbIcons.Group : HbIcons.User;

        public override string Name => _displayGroup ? _groupName : _subjectName;

        public override string? Value => _displayGroup || _subjectIsGroup ? HbText.Get(HbKeys.Tree.Node.GroupLower) : HbText.Get(HbKeys.Tree.Node.UserLower);

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RemoveMembershipCommand()
        };
    }

    public sealed class AdminTablespacesNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;

        public AdminTablespacesNode(IHbAdminService admin)
        {
            _admin = admin;
        }

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.Tablespace;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Tablespaces);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new CreateTablespaceCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            return _admin.GetTablespacesAsync().GetAwaiter().GetResult()
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .Select(t => Child(new AdminTablespaceInfoNode(_admin, t.Id, t.Name, t.ConnectionString)))
                .ToList();
        }
    }

    public sealed class AdminTablespaceInfoNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;
        private readonly int _id;
        private readonly string _name;
        private readonly string? _connection;

        public AdminTablespaceInfoNode(IHbAdminService admin, int id, string name, string? connection)
        {
            _admin = admin;
            _id = id;
            _name = name;
            _connection = connection;
        }

        public IHbAdminService Admin => _admin;

        public int TablespaceId => _id;

        public string TablespaceName => _name;

        public override string ImageKey => HbIcons.Tablespace;

        public override string Name => _name;

        public override string? Comment => _connection;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new DeleteTablespaceCommand()
        };
    }

    public sealed class AdminAclNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;

        public AdminAclNode(IHbAdminService admin)
        {
            _admin = admin;
        }

        public IHbAdminService Admin => _admin;

        public override string ImageKey => HbIcons.Admin;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Acl);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new GrantAclCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var acl = _admin.GetAclAsync().GetAwaiter().GetResult();
            var users = _admin.GetUsersAsync().GetAwaiter().GetResult();
            var groups = _admin.GetGroupsAsync().GetAwaiter().GetResult();
            var groupIds = groups.Select(g => g.Id).ToHashSet();
            var subjects = users.Concat(groups).ToDictionary(s => s.Id, s => s.Name);
            var tablespaces = _admin.GetTablespacesAsync().GetAwaiter().GetResult()
                .ToDictionary(t => t.Id, t => t.Name);
            return acl
                .Select(a => new
                {
                    Entry = a,
                    Subject = subjects.GetValueOrDefault(a.SubjectId) ?? ("#" + a.SubjectId),
                    Tablespace = tablespaces.GetValueOrDefault(a.ObjectId) ?? ("#" + a.ObjectId),
                    IsGroup = groupIds.Contains(a.SubjectId)
                })
                .OrderBy(x => x.Subject, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Tablespace, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Entry.Id)
                .Select(x => Child(new AdminAclEntryNode(
                    _admin,
                    x.Entry.Id,
                    x.Entry.SubjectId,
                    x.Entry.ObjectId,
                    x.Subject,
                    x.IsGroup,
                    x.Tablespace,
                    x.Entry.Permissions)))
                .ToList();
        }
    }

    public sealed class AdminAclEntryNode : HbTreeNode
    {
        private readonly IHbAdminService _admin;
        private readonly int _permission;

        public AdminAclEntryNode(
            IHbAdminService admin,
            int id,
            int subjectId,
            int objectId,
            string subject,
            bool isGroup,
            string tablespace,
            int permission)
        {
            _admin = admin;
            EntryId = id;
            SubjectId = subjectId;
            ObjectId = objectId;
            Subject = subject;
            IsGroup = isGroup;
            Tablespace = tablespace;
            _permission = permission;
        }

        public IHbAdminService Admin => _admin;

        public int EntryId { get; }

        public int SubjectId { get; }

        public int ObjectId { get; }

        public string Subject { get; }

        public string Tablespace { get; }

        public bool IsGroup { get; }

        public override string ImageKey => IsGroup ? HbIcons.Group : HbIcons.User;

        public override string Name => Subject + " → " + Tablespace;

        public override string? Value => _permission != 0 ? HbText.Get(HbKeys.Tree.Node.Allowed) : HbText.Get(HbKeys.Tree.Node.Denied);

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RevokeAclCommand()
        };
    }

    internal static class AdminNodeHelpers
    {
        public static string RolesOf(AdminSubjectDto user, IReadOnlyList<AdminMembershipDto> memberships, IReadOnlyDictionary<int, string> groupMap)
        {
            return string.Join(", ", memberships
                .Where(m => m.SubjectId == user.Id)
                .Select(m => groupMap.GetValueOrDefault(m.GroupId, "#" + m.GroupId)));
        }

        public static string MembersOf(AdminSubjectDto group, IReadOnlyList<AdminMembershipDto> memberships, IReadOnlyDictionary<int, string> userMap)
        {
            return string.Join(", ", memberships
                .Where(m => m.GroupId == group.Id)
                .Select(m => userMap.GetValueOrDefault(m.SubjectId, "#" + m.SubjectId)));
        }
    }

    public sealed class CurrencyProvidersAdminNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.Provider;

        public override string Name => HbText.Get(HbKeys.Tree.Node.CurrencyProviders);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var catalog = CurrencySettingsHelper.Catalog(Context);
            if (catalog is null)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.ProvidersCatalogUnavailable))) };
            }

            return new IHbTreeNode[] { Child(new ProviderSettingsNode(catalog)) };
        }
    }

    public sealed class ProviderSettingsNode : HbTreeNode
    {
        private readonly ICurrencyProviderCatalog _catalog;

        public ProviderSettingsNode(ICurrencyProviderCatalog catalog)
        {
            _catalog = catalog;
        }

        public override string ImageKey => HbIcons.Provider;

        public override string Name => HbText.Get(HbKeys.Tree.Node.Providers);

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var settings = CurrencySettingsHelper.SettingsService(Context)?.Load() ?? new CurrencySettings();
            var disabled = new HashSet<string>(settings.DisabledProviders, StringComparer.OrdinalIgnoreCase);
            return _catalog.Providers
                .Select(p => Child(new ProviderAdminNode(p, !disabled.Contains(p.Name))))
                .ToList();
        }
    }

    public sealed class ProviderAdminNode : HbTreeNode
    {
        private readonly ICurrencyRatesProvider _provider;
        private readonly bool _enabled;

        public ProviderAdminNode(ICurrencyRatesProvider provider, bool enabled)
        {
            _provider = provider;
            _enabled = enabled;
        }

        public override string ImageKey => HbIcons.Provider;

        public override string Name => _provider.Name;

        public override string? Value => _enabled ? HbText.Get(HbKeys.Tree.Node.Enabled) : HbText.Get(HbKeys.Tree.Node.Disabled);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new ToggleProviderCommand(_provider.Name, _enabled),
            new EnableAllCurrenciesCommand(_provider.Name),
            new DisableAllCurrenciesCommand(_provider.Name),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var settings = CurrencySettingsHelper.SettingsService(Context)?.Load() ?? new CurrencySettings();
            var all = CurrencySettingsHelper.ProviderCurrencies(_provider);
            var enabled = CurrencySettingsHelper.EnabledCurrencies(_provider, settings);
            var enabledSet = new HashSet<string>(enabled, StringComparer.OrdinalIgnoreCase);

            return all
                .Select(code => Child(new CurrencyAdminNode(_provider.Name, code, enabledSet.Contains(code))))
                .ToList();
        }
    }

    public sealed class CurrencyAdminNode : HbTreeNode
    {
        private readonly string _providerName;
        private readonly string _code;
        private readonly bool _enabled;

        public CurrencyAdminNode(string providerName, string code, bool enabled)
        {
            _providerName = providerName;
            _code = code;
            _enabled = enabled;
        }

        public override string ImageKey => HbIcons.Rate;

        public override string Name => _code;

        public override string? Value => _enabled ? HbText.Get(HbKeys.Tree.Node.BaseCurrencyEnabled) : HbText.Get(HbKeys.Tree.Node.BaseCurrencyDisabled);

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new ToggleCurrencyCommand(_providerName, _code, _enabled),
            new RefreshCommand()
        };
    }

    public sealed class BaseCurrencyAdminNode : HbTreeNode
    {
        public override string ImageKey => HbIcons.Currencies;

        public override string Name => HbText.Get(HbKeys.Tree.Node.BaseCurrency);

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new CreateBaseCurrencyCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var tablespace = Context?.Tablespaces.FirstOrDefault();
            if (tablespace is null)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.NoTablespaces))) };
            }

            IHbSession session;
            try
            {
                session = Context!.GetSession(tablespace);
            }
            catch
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.SessionUnavailable))) };
            }

            var accounts = session.GetService<IAccountsService>().GetAccountsAsync().GetAwaiter().GetResult();
            var baseAccount = accounts.FirstOrDefault(a => a.Code == "1");
            if (baseAccount is null)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.BaseAccountNotFound))) };
            }

            var activeBase = session.GetService<IBaseCurrencyService>().GetActiveBaseCurrencyAsync().GetAwaiter().GetResult();
            var subs = accounts
                .Where(a => a.ParentAccountId == baseAccount.Id)
                .OrderBy(a => a.Code, new BaseCodeComparer())
                .ToList();

            if (subs.Count == 0)
            {
                return new IHbTreeNode[] { Child(new PlaceholderNode(HbText.Get(HbKeys.Tree.Node.NoBaseCurrencySubaccounts))) };
            }

            return subs
                .Select(a => Child(new BaseCurrencyAccountNode(a, string.Equals(a.CurrencyCode, activeBase, StringComparison.OrdinalIgnoreCase))))
                .ToList();
        }
    }

    public sealed class BaseCurrencyAccountNode : HbTreeNode
    {
        private readonly Account _account;
        private readonly bool _isActive;

        public BaseCurrencyAccountNode(Account account, bool isActive)
        {
            _account = account;
            _isActive = isActive;
        }

        public override string ImageKey => HbIcons.Rate;

        public override string Name => _account.Code + " — " + _account.Name;

        public override string? Value => _account.CurrencyCode;

        public override string? Comment => _isActive ? HbText.Get(HbKeys.Tree.Node.Active) : null;
    }

    internal sealed class BaseCodeComparer : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            var xs = (x ?? string.Empty).Split('.');
            var ys = (y ?? string.Empty).Split('.');
            int n = Math.Max(xs.Length, ys.Length);
            for (int i = 0; i < n; i++)
            {
                var a = i < xs.Length ? xs[i] : string.Empty;
                var b = i < ys.Length ? ys[i] : string.Empty;
                if (int.TryParse(a, out var ai) && int.TryParse(b, out var bi))
                {
                    if (ai != bi) return ai.CompareTo(bi);
                }
                else
                {
                    var c = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                }
            }

            return 0;
        }
    }

    internal static class CurrencySettingsHelper
    {
        public static ICurrencyProviderCatalog? Catalog(HbTreeContext? context)
        {
            try
            {
                return context?.Factory.GetSystemService(typeof(ICurrencyProviderCatalog)) as ICurrencyProviderCatalog;
            }
            catch
            {
                return null;
            }
        }

        public static ICurrencySettingsService? SettingsService(HbTreeContext? context)
        {
            try
            {
                return context?.Factory.GetSystemService(typeof(ICurrencySettingsService)) as ICurrencySettingsService;
            }
            catch
            {
                return null;
            }
        }

        public static IReadOnlyList<ICurrencyRatesProvider> EnabledProviders(ICurrencyProviderCatalog catalog, CurrencySettings settings)
        {
            var disabled = new HashSet<string>(settings.DisabledProviders, StringComparer.OrdinalIgnoreCase);
            return catalog.Providers.Where(p => !disabled.Contains(p.Name)).ToList();
        }

        public static IReadOnlyList<string> ProviderCurrencies(ICurrencyRatesProvider provider)
        {
            var result = new List<string>();
            try
            {
                foreach (var currency in provider.GetCurrenciesAsync().GetAwaiter().GetResult())
                {
                    if (!result.Contains(currency.Abbreviation, StringComparer.OrdinalIgnoreCase))
                    {
                        result.Add(currency.Abbreviation);
                    }
                }
            }
            catch
            {
            }

            return result;
        }

        public static IReadOnlyList<string> EnabledCurrencies(ICurrencyRatesProvider provider, CurrencySettings settings)
        {
            var all = ProviderCurrencies(provider);
            if (!settings.DisabledCurrenciesByProvider.TryGetValue(provider.Name, out var disabled) || disabled.Count == 0)
            {
                return all;
            }

            var set = new HashSet<string>(disabled, StringComparer.OrdinalIgnoreCase);
            return all.Where(c => !set.Contains(c)).ToList();
        }
    }

    public sealed class PlaceholderNode : HbTreeNode
    {
        private readonly string _name;

        public PlaceholderNode(string name)
        {
            _name = name;
        }

        public override string ImageKey => HbIcons.Default;

        public override string Name => _name;
    }
}
