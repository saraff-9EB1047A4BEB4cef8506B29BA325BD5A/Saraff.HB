using HB.Application;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Nodes
{
    public interface IAccountPropertyTarget
    {
        IAccountsService AccountsService { get; }

        Account Account { get; }
    }

    public abstract class AccountPropertiesRootNode : TablespaceChildNode
    {
        protected AccountPropertiesRootNode(string tablespace, string title, AccountDomain domain, IAccountsService accountsService)
            : base(tablespace)
        {
            Title = title;
            Domain = domain;
            AccountsService = accountsService;
        }

        public string Title { get; }

        public AccountDomain Domain { get; }

        public IAccountsService AccountsService { get; }

        public override string Name => Title;

        public override bool HasChilds => true;

        protected virtual IEnumerable<HbTreeNodeCommand> RootCommands => new HbTreeNodeCommand[] { new RefreshCommand() };

        public override IEnumerable<HbTreeNodeCommand> Commands => RootCommands;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var accounts = AccountsService.GetAccountsAsync().GetAwaiter().GetResult();
            return BuildChildren(accounts).Select(Child).ToList();
        }

        protected abstract IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts);

        protected static IEnumerable<Account> ByCode(IEnumerable<Account> accounts)
            => accounts.OrderBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);

        protected static IEnumerable<Account> ByName(IEnumerable<Account> accounts)
            => accounts.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(a => a.Code, StringComparer.OrdinalIgnoreCase);

        protected static IEnumerable<IHbTreeNode> SortByName(IEnumerable<IHbTreeNode> nodes)
            => nodes.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase);

        protected IEnumerable<IHbTreeNode> BuildGroupedChildren(
            IReadOnlyList<Account> accounts,
            Func<IAccountsService, Account, IHbTreeNode> articleFactory)
        {
            var groups = accounts.Where(a => a.Domain == Domain && a.Kind == AccountKind.Group).ToList();
            var articles = accounts.Where(a => a.Domain == Domain && a.Kind == AccountKind.Article).ToList();
            var groupIds = groups.Select(g => g.Id).ToHashSet();

            var result = new List<IHbTreeNode>();
            result.AddRange(groups.Select(g => new AccountReadOnlyGroupPropertyNode(AccountsService, g, articleFactory)));
            result.AddRange(articles
                .Where(a => a.ParentAccountId is null || !groupIds.Contains(a.ParentAccountId.Value))
                .Select(a => articleFactory(AccountsService, a)));
            return SortByName(result);
        }
    }

    public sealed class ExpensePropertiesRootNode : AccountPropertiesRootNode
    {
        public ExpensePropertiesRootNode(string tablespace, string title, IAccountsService accountsService)
            : base(tablespace, title, AccountDomain.Expense, accountsService)
        {
        }

        public override string ImageKey => HbIcons.Expenses;

        protected override IEnumerable<HbTreeNodeCommand> RootCommands => new HbTreeNodeCommand[]
        {
            new AddExpenseGroupPropertyCommand(),
            new RefreshCommand()
        };

        protected override IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts)
        {
            var groups = accounts.Where(a => a.Domain == Domain && a.Kind == AccountKind.Group).ToList();
            var articles = accounts.Where(a => a.Domain == Domain && a.Kind == AccountKind.Article).ToList();
            var groupIds = groups.Select(g => g.Id).ToHashSet();
            var topGroups = groups.Where(g => g.ParentAccountId is null || !groupIds.Contains(g.ParentAccountId.Value)).ToList();

            var result = SortByName(topGroups
                .Select(g => (IHbTreeNode)new ExpenseGroupPropertyNode(AccountsService, g)))
                .ToList();
            var ungrouped = articles.Where(a => a.ParentAccountId is null || !groupIds.Contains(a.ParentAccountId.Value)).ToList();
            if (ungrouped.Count > 0)
            {
                result.Add(new UngroupedExpensesPropertyNode(AccountsService, ByName(ungrouped).ToList()));
            }

            return result;
        }
    }

    public sealed class ProfitPropertiesRootNode : AccountPropertiesRootNode
    {
        public ProfitPropertiesRootNode(string tablespace, string title, IAccountsService accountsService)
            : base(tablespace, title, AccountDomain.Profit, accountsService)
        {
        }

        public override string ImageKey => HbIcons.Profits;

        protected override IEnumerable<HbTreeNodeCommand> RootCommands => new HbTreeNodeCommand[]
        {
            new AddProfitPropertyCommand(),
            new RefreshCommand()
        };

        protected override IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts)
            => BuildGroupedChildren(accounts, (service, account) => new ProfitPropertyNode(service, account));
    }

    public sealed class CurrencyPropertiesRootNode : AccountPropertiesRootNode
    {
        public CurrencyPropertiesRootNode(string tablespace, string title, IAccountsService accountsService)
            : base(tablespace, title, AccountDomain.Currency, accountsService)
        {
        }

        public override string ImageKey => HbIcons.CurrencyOps;

        protected override IEnumerable<HbTreeNodeCommand> RootCommands => new HbTreeNodeCommand[]
        {
            new AddCurrencyPropertyCommand(),
            new RefreshCommand()
        };

        protected override IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts)
            => BuildGroupedChildren(accounts, (service, account) => new CurrencyPropertyNode(service, account));
    }

    public sealed class DepositPropertiesRootNode : AccountPropertiesRootNode
    {
        public DepositPropertiesRootNode(string tablespace, string title, IAccountsService accountsService)
            : base(tablespace, title, AccountDomain.Deposit, accountsService)
        {
        }

        public override string ImageKey => HbIcons.Deposits;

        protected override IEnumerable<HbTreeNodeCommand> RootCommands => new HbTreeNodeCommand[]
        {
            new AddDepositPropertyCommand(),
            new RefreshCommand()
        };

        protected override IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts)
            => BuildGroupedChildren(accounts, (service, account) => new DepositPropertyNode(service, account));
    }

    public sealed class LiabilityPropertiesRootNode : AccountPropertiesRootNode
    {
        public LiabilityPropertiesRootNode(string tablespace, string title, IAccountsService accountsService)
            : base(tablespace, title, AccountDomain.Liability, accountsService)
        {
        }

        public override string ImageKey => HbIcons.Liabilities;

        protected override IEnumerable<IHbTreeNode> BuildChildren(IReadOnlyList<Account> accounts)
        {
            return new IHbTreeNode[]
            {
                new LiabilityKindPropertyNode(AccountsService, HbText.Get(HbKeys.Tree.Node.Debtors), OperationKind.Receivable, "6"),
                new LiabilityKindPropertyNode(AccountsService, HbText.Get(HbKeys.Tree.Node.Creditors), OperationKind.Payable, "7")
            };
        }
    }

    public abstract class AccountPropertyNode : HbTreeNode, IAccountPropertyTarget
    {
        protected AccountPropertyNode(IAccountsService accountsService, Account account)
        {
            AccountsService = accountsService;
            Account = account;
        }

        public IAccountsService AccountsService { get; }

        public Account Account { get; }

        public override string Name => Account.Name;

        public override string? Value => Account.Code;

        public virtual bool CanDelete => true;

        public virtual bool CanToggleHidden => Account.Code.Contains('.');

        protected IEnumerable<HbTreeNodeCommand> RenameAndDeleteCommands()
        {
            yield return new RenameAccountPropertyCommand();
            if (CanToggleHidden)
            {
                yield return new ToggleHiddenAccountPropertyCommand(this);
            }

            if (CanDelete)
            {
                yield return new DeleteAccountPropertyCommand();
            }
        }
    }

    public sealed class ExpenseGroupPropertyNode : AccountPropertyNode
    {
        public ExpenseGroupPropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => HbIcons.Group;

        public override bool HasChilds => true;

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var accounts = AccountsService.GetAccountsAsync().GetAwaiter().GetResult();
            var nodes = new List<IHbTreeNode>();
            nodes.AddRange(accounts
                .Where(a => a.Domain == AccountDomain.Expense
                    && a.Kind == AccountKind.Group
                    && a.ParentAccountId == Account.Id)
                .Select(a => Child(new ExpenseGroupPropertyNode(AccountsService, a))));
            nodes.AddRange(accounts
                .Where(a => a.Domain == AccountDomain.Expense
                    && a.Kind == AccountKind.Article
                    && a.ParentAccountId == Account.Id)
                .Select(a => Child(new ExpenseArticlePropertyNode(AccountsService, a))));
            return nodes.OrderBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public override IEnumerable<HbTreeNodeCommand> Commands
        {
            get
            {
                if (ExpenseAccountCodes.IsKindGroup(Account))
                {
                    yield return new AddExpenseArticlePropertyCommand();
                }

                yield return new RenameAccountPropertyCommand();
                if (CanToggleHidden)
                {
                    yield return new ToggleHiddenAccountPropertyCommand(this);
                }

                yield return new DeleteAccountPropertyCommand();
                yield return new RefreshCommand();
            }
        }
    }

    public sealed class ExpenseArticlePropertyNode : AccountPropertyNode
    {
        public ExpenseArticlePropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => HbIcons.ExpenseItem;

        public override IEnumerable<HbTreeNodeCommand> Commands
        {
            get
            {
                yield return new RenameAccountPropertyCommand();
                yield return new MoveExpenseArticlePropertyCommand();
                yield return new MergeExpenseArticlePropertyCommand();
                if (CanToggleHidden)
                {
                    yield return new ToggleHiddenAccountPropertyCommand(this);
                }

                if (CanDelete)
                {
                    yield return new DeleteAccountPropertyCommand();
                }
            }
        }
    }

    public sealed class UngroupedExpensesPropertyNode : HbTreeNode
    {
        private readonly IAccountsService _accountsService;
        private readonly IReadOnlyList<Account> _articles;

        public UngroupedExpensesPropertyNode(IAccountsService accountsService, IReadOnlyList<Account> articles)
        {
            _accountsService = accountsService;
            _articles = articles;
        }

        public IAccountsService AccountsService => _accountsService;

        public override string ImageKey => HbIcons.Group;

        public override string Name => HbText.Get(HbKeys.Reports.Tree.Ungrouped);

        public override bool HasChilds => _articles.Count > 0;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[] { new RefreshCommand() };

        public override IEnumerable<IHbTreeNode> GetChildren()
            => _articles.Select(a => Child(new ExpenseArticlePropertyNode(_accountsService, a))).ToList();
    }

    public sealed class AccountReadOnlyGroupPropertyNode : HbTreeNode, IAccountPropertyTarget
    {
        private readonly IAccountsService _accountsService;
        private readonly Func<IAccountsService, Account, IHbTreeNode> _articleFactory;

        public AccountReadOnlyGroupPropertyNode(
            IAccountsService accountsService,
            Account account,
            Func<IAccountsService, Account, IHbTreeNode> articleFactory)
        {
            _accountsService = accountsService;
            Account = account;
            _articleFactory = articleFactory;
        }

        public IAccountsService AccountsService => _accountsService;

        public Account Account { get; }

        public override string ImageKey => HbIcons.Group;

        public override string Name => Account.Name;

        public override string? Value => Account.Code;

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands
        {
            get
            {
                if (Account.Code.Contains('.'))
                {
                    yield return new ToggleHiddenAccountPropertyCommand(this);
                }

                yield return new RefreshCommand();
            }
        }

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var accounts = _accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            return accounts
                .Where(a => a.Domain == Account.Domain
                    && a.Kind == AccountKind.Article
                    && a.ParentAccountId == Account.Id)
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                .Select(a => Child(_articleFactory(_accountsService, a)))
                .ToList();
        }
    }

    public sealed class ProfitPropertyNode : AccountPropertyNode
    {
        public ProfitPropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => HbIcons.ProfitItem;

        public override IEnumerable<HbTreeNodeCommand> Commands => RenameAndDeleteCommands();
    }

    public sealed class DepositPropertyNode : AccountPropertyNode
    {
        public DepositPropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => HbIcons.DepositItem;

        public override IEnumerable<HbTreeNodeCommand> Commands => RenameAndDeleteCommands();
    }

    public sealed class CurrencyPropertyNode : AccountPropertyNode
    {
        public CurrencyPropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => HbIcons.Rate;

        public override string? Value => string.IsNullOrWhiteSpace(Account.CurrencyCode)
            ? HbText.Get(HbKeys.Tree.Node.NoCode)
            : Account.CurrencyCode;

        public override string? Comment => Account.Code;

        public override bool CanDelete => !Account.Code.StartsWith("1.", StringComparison.Ordinal);

        public override IEnumerable<HbTreeNodeCommand> Commands
        {
            get
            {
                yield return new EditCurrencyPropertyCommand();
                if (CanToggleHidden)
                {
                    yield return new ToggleHiddenAccountPropertyCommand(this);
                }

                if (CanDelete)
                {
                    yield return new DeleteAccountPropertyCommand();
                }
            }
        }
    }

    public sealed class LiabilityKindPropertyNode : HbTreeNode
    {
        private readonly IAccountsService _accountsService;

        public LiabilityKindPropertyNode(
            IAccountsService accountsService,
            string title,
            OperationKind operationKind,
            string groupCode)
        {
            _accountsService = accountsService;
            Title = title;
            OperationKind = operationKind;
            GroupCode = groupCode;
        }

        public string Title { get; }

        public OperationKind OperationKind { get; }

        public string GroupCode { get; }

        public IAccountsService AccountsService => _accountsService;

        public override string ImageKey => HbIcons.Group;

        public override string Name => Title;

        public override bool HasChilds => true;

        public override IEnumerable<HbTreeNodeCommand> Commands => new HbTreeNodeCommand[]
        {
            new AddLiabilityCounterpartyPropertyCommand(),
            new RefreshCommand()
        };

        public override IEnumerable<IHbTreeNode> GetChildren()
        {
            var accounts = _accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            return accounts
                .Where(a => a.Kind == AccountKind.Article && LiabilityDraft.IsCounterparty(a, OperationKind))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
                .Select(a => Child(new LiabilityCounterpartyPropertyNode(_accountsService, a)))
                .ToList();
        }
    }

    public sealed class LiabilityCounterpartyPropertyNode : AccountPropertyNode
    {
        public LiabilityCounterpartyPropertyNode(IAccountsService accountsService, Account account)
            : base(accountsService, account)
        {
        }

        public override string ImageKey => LiabilityDraft.IsCounterparty(Account, OperationKind.Receivable)
            ? HbIcons.Debtor
            : HbIcons.Creditor;

        public override IEnumerable<HbTreeNodeCommand> Commands => RenameAndDeleteCommands();
    }
}
