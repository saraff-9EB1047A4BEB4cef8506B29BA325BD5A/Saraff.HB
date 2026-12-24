using HB.Application;
using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree.Commands
{
    public sealed class RefreshCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Common.Refresh);

        public override string ImageKey => HbIcons.Refresh;

        public override void Invoke(IHbTree tree, IHbTreeNode node) => tree.Refresh(node);
    }

    public sealed class AddAccountGroupCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddExpenseGroup);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.NewExpenseGroup));
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            var session = (node as TablespaceChildNode)?.Session ?? throw new InvalidOperationException();
            var code = "G" + (DateTime.UtcNow.Ticks % 1000000);
            session.GetService<IAccountsService>()
                .AddAccountAsync(new Account { Code = code, Name = name, Kind = AccountKind.Group, Domain = AccountDomain.Expense })
                .GetAwaiter().GetResult();
            tree.Refresh(node);
        }
    }

    public sealed class AddExpenseCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.AddExpense);

        public override string ImageKey => HbIcons.Add;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var session = (node as TablespaceChildNode)?.Session ?? throw new InvalidOperationException();
            var branch = BranchRefresh.FindBranch(tree, node);
            var accountsService = session.GetService<IAccountsService>();
            var transactionsService = session.GetService<ITransactionsService>();

            var presetDate = node switch
            {
                OperationsDateNode d => d.Date,
                OperationsMonthNode m => new DateTime(m.Year, m.Month, DateTime.DaysInMonth(m.Year, m.Month)),
                _ => DateTime.Today
            };

            IReadOnlyList<Account> accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            (long Id, DateTime Date)? lastSaved = null;

            string? Save(ExpenseDraft draft)
            {
                try
                {
                    accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
                    var group = accounts.First(a => a.Id == draft.GroupId);
                    var currencyAccount = accounts.First(a => a.Id == draft.CurrencyAccountId);

                    var existing = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Expense
                        && a.Kind == AccountKind.Article
                        && a.ParentAccountId == draft.GroupId
                        && string.Equals(a.Name, draft.ArticleName, StringComparison.OrdinalIgnoreCase));
                    int articleId;
                    if (existing is not null)
                    {
                        articleId = existing.Id;
                    }
                    else
                    {
                        articleId = accountsService.AddAccountAsync(new Account
                        {
                            Code = ExpenseCommandHelper.NextArticleCode(accounts, group),
                            Name = draft.ArticleName,
                            Kind = AccountKind.Article,
                            Domain = AccountDomain.Expense,
                            ParentAccountId = group.Id
                        }).GetAwaiter().GetResult();
                    }

                    long id = transactionsService.AddTransactionAsync(new Transaction
                    {
                        Date = draft.Date,
                        DebitAccountId = currencyAccount.Id,
                        CreditAccountId = articleId,
                        Amount = draft.Amount,
                        Quantity = 1,
                        OperationKind = OperationKind.None
                    }).GetAwaiter().GetResult();

                    lastSaved = (id, draft.Date);
                    return null;
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            }

            using var form = new AddExpenseForm(accounts, presetDate, Save, null,
                name => ExpenseCommandHelper.CreateGroup(accountsService, name),
                (group, name) => ExpenseCommandHelper.CreateArticle(accountsService, group, name),
                (name, currencyCode) => OperationAccounts.Create(accountsService, name, currencyCode));
            form.ShowDialog();
            if (lastSaved is { } saved)
            {
                try
                {
                    if (branch is null)
                    {
                        tree.Refresh(node);
                    }
                    else
                    {
                        BranchRefresh.RefreshAndSelect(tree, branch, saved.Date, saved.Id);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Command.ExpenseSavedTreeOutdated), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    internal static class ExpenseCommandHelper
    {
        public static string NextArticleCode(IReadOnlyList<Account> accounts, Account group)
            => ExpenseAccountCodes.NextArticleCode(accounts, group);

        public static Account CreateGroup(IAccountsService accountsService, string name)
        {
            if (name.Length > 256)
            {
                throw new ArgumentException(HbText.Get(HbKeys.Errors.Account.NameTooLong));
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.NameStartsWithDot));
            }

            var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            var codes = accounts.Select(a => a.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int suffix = 1;
            string code;
            do
            {
                code = "G" + suffix++;
            }
            while (codes.Contains(code));

            var account = new Account
            {
                Code = code,
                Name = name,
                Kind = AccountKind.Group,
                Domain = AccountDomain.Expense
            };
            account.Id = accountsService.AddAccountAsync(account).GetAwaiter().GetResult();
            return account;
        }

        public static Account CreateArticle(IAccountsService accountsService, Account group, string name)
        {
            if (name.Length > 256)
            {
                throw new ArgumentException(HbText.Get(HbKeys.Errors.Account.NameTooLong));
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.NameStartsWithDot));
            }

            var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            var existing = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Expense
                && a.Kind == AccountKind.Article
                && a.ParentAccountId == group.Id
                && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                return existing;
            }

            var account = new Account
            {
                Code = NextArticleCode(accounts, group),
                Name = name,
                Kind = AccountKind.Article,
                Domain = AccountDomain.Expense,
                ParentAccountId = group.Id
            };
            account.Id = accountsService.AddAccountAsync(account).GetAwaiter().GetResult();
            return account;
        }
    }

    internal static class BranchRefresh
    {
        public static void RefreshAndSelect(IHbTree tree, OperationsBranchNode branch, DateTime date, long? transactionId = null)
        {
            tree.Refresh(branch);
            tree.Expand(branch);
            var month = tree.GetVisibleChildren(branch).OfType<OperationsMonthNode>()
                .FirstOrDefault(m => m.Year == date.Year && m.Month == date.Month);
            if (month is null)
            {
                var year = tree.GetVisibleChildren(branch).OfType<OperationsYearNode>()
                    .FirstOrDefault(y => y.Year == date.Year);
                if (year is not null)
                {
                    tree.Expand(year);
                    month = tree.GetVisibleChildren(year).OfType<OperationsMonthNode>()
                        .FirstOrDefault(m => m.Month == date.Month);
                }
            }

            if (month is null)
            {
                tree.SelectNode(branch);
                return;
            }

            tree.Expand(month);
            IHbTreeNode parent = month;
            if (month.HasDateLevel)
            {
                var day = tree.GetVisibleChildren(month).OfType<OperationsDateNode>().FirstOrDefault(d => d.Date == date.Date);
                if (day is not null)
                {
                    tree.Expand(day);
                    parent = day;
                }
            }

            var row = transactionId is long id
                ? tree.GetVisibleChildren(parent).OfType<OperationNode>().FirstOrDefault(op => op.Transaction.Id == id)
                : null;
            tree.SelectNode((IHbTreeNode?)row ?? parent);
        }

        public static OperationsBranchNode? FindBranch(IHbTree tree, IHbTreeNode node)
        {
            IHbTreeNode? current = node;
            while (current is not null && current is not OperationsBranchNode)
            {
                current = tree.GetParent(current);
            }

            return current as OperationsBranchNode;
        }
    }

    public sealed class EditExpenseCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.EditExpense);

        public override string ImageKey => HbIcons.Edit;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var op = node as OperationNode ?? throw new InvalidOperationException();
            var branch = BranchRefresh.FindBranch(tree, node);
            var session = op.Session;
            var accountsService = session.GetService<IAccountsService>();
            var transactionsService = session.GetService<ITransactionsService>();
            var original = op.Transaction;

            var accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
            DateTime? savedDate = null;

            string? Save(ExpenseDraft draft)
            {
                try
                {
                    accounts = accountsService.GetAccountsAsync().GetAwaiter().GetResult();
                    var group = accounts.First(a => a.Id == draft.GroupId);
                    var currencyAccount = accounts.First(a => a.Id == draft.CurrencyAccountId);

                    var existing = accounts.FirstOrDefault(a => a.Domain == AccountDomain.Expense
                        && a.Kind == AccountKind.Article
                        && a.ParentAccountId == draft.GroupId
                        && string.Equals(a.Name, draft.ArticleName, StringComparison.OrdinalIgnoreCase));
                    int articleId;
                    if (existing is not null)
                    {
                        articleId = existing.Id;
                    }
                    else
                    {
                        articleId = accountsService.AddAccountAsync(new Account
                        {
                            Code = ExpenseCommandHelper.NextArticleCode(accounts, group),
                            Name = draft.ArticleName,
                            Kind = AccountKind.Article,
                            Domain = AccountDomain.Expense,
                            ParentAccountId = group.Id
                        }).GetAwaiter().GetResult();
                    }

                    transactionsService.UpdateTransactionAsync(new Transaction
                    {
                        Id = original.Id,
                        Date = draft.Date,
                        DebitAccountId = currencyAccount.Id,
                        CreditAccountId = articleId,
                        Amount = draft.Amount,
                        Quantity = original.Quantity,
                        OperationKind = original.OperationKind,
                        Comment = original.Comment,
                        CounterpartyName = original.CounterpartyName
                    }).GetAwaiter().GetResult();

                    savedDate = draft.Date;
                    return null;
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }
            }

            using var form = new AddExpenseForm(accounts, original.Date, Save, original,
                name => ExpenseCommandHelper.CreateGroup(accountsService, name),
                (group, name) => ExpenseCommandHelper.CreateArticle(accountsService, group, name),
                (name, currencyCode) => OperationAccounts.Create(accountsService, name, currencyCode));
            form.ShowDialog();
            if (branch is not null && savedDate is { } date)
            {
                try
                {
                    BranchRefresh.RefreshAndSelect(tree, branch, date, original.Id);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Command.ExpenseSavedTreeOutdated), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    public sealed class DeleteExpenseCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.DeleteExpense);

        public override string ImageKey => HbIcons.Delete;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var op = node as OperationNode ?? throw new InvalidOperationException();
            var branch = BranchRefresh.FindBranch(tree, node);
            var session = op.Session;
            var tx = op.Transaction;

            var text = HbText.Format(HbKeys.Tree.Command.DeleteExpenseConfirm, op.Name, tx.Date.ToString("yyyy-MM-dd"), op.Value);
            if (MessageBox.Show(text, HbText.Get(HbKeys.Tree.Command.DeleteExpenseCaption), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                session.GetService<ITransactionsService>().DeleteTransactionAsync(tx.Id).GetAwaiter().GetResult();
                if (branch is not null)
                {
                    BranchRefresh.RefreshAndSelect(tree, branch, tx.Date);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, HbText.Get(HbKeys.Tree.Command.DeleteExpenseCaption), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    public sealed class PeriodCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Command.Period);

        public override string ImageKey => HbIcons.Period;

        public override IEnumerable<HbTreeNodeCommand> Items => new HbTreeNodeCommand[]
        {
            new PeriodSubmenuCommand(HbText.Get(HbKeys.Tree.Period.CurrentMenu), new[] { HbPeriod.Kind.CurrentDay, HbPeriod.Kind.CurrentMonth, HbPeriod.Kind.CurrentQuarter, HbPeriod.Kind.CurrentYear }, HbIcons.PeriodCurrent),
            new PeriodSubmenuCommand(HbText.Get(HbKeys.Tree.Period.PreviousMenu), new[] { HbPeriod.Kind.PreviousDay, HbPeriod.Kind.PreviousMonth, HbPeriod.Kind.PreviousQuarter, HbPeriod.Kind.PreviousYear }, HbIcons.PeriodPrevious),
            new PeriodSubmenuCommand(HbText.Get(HbKeys.Tree.Period.BeforeLastMenu), new[] { HbPeriod.Kind.DayBeforeYesterday, HbPeriod.Kind.MonthBeforeLast, HbPeriod.Kind.QuarterBeforeLast, HbPeriod.Kind.YearBeforeLast }, HbIcons.PeriodBeforeLast),
            new CustomPeriodCommand()
        };
    }

    public sealed class PeriodSubmenuCommand : HbTreeNodeCommand
    {
        private readonly string _name;
        private readonly HbPeriod.Kind[] _kinds;
        private readonly string _imageKey;

        public PeriodSubmenuCommand(string name, HbPeriod.Kind[] kinds, string imageKey)
        {
            _name = name;
            _kinds = kinds;
            _imageKey = imageKey;
        }

        public override string Name => _name;

        public override string ImageKey => _imageKey;

        public override IEnumerable<HbTreeNodeCommand> Items => _kinds
            .Select(k => (HbTreeNodeCommand)new SetPeriodCommand(k, PeriodCommandHelper.LabelFor(k)));
    }

    public sealed class SetPeriodCommand : HbTreeNodeCommand
    {
        private readonly HbPeriod.Kind _kind;
        private readonly string _label;

        public SetPeriodCommand(HbPeriod.Kind kind, string label)
        {
            _kind = kind;
            _label = label;
        }

        public override string Name => _label;

        public override string ImageKey => _kind switch
        {
            HbPeriod.Kind.CurrentDay or HbPeriod.Kind.PreviousDay or HbPeriod.Kind.DayBeforeYesterday => HbIcons.PeriodDay,
            HbPeriod.Kind.CurrentMonth or HbPeriod.Kind.PreviousMonth or HbPeriod.Kind.MonthBeforeLast => HbIcons.PeriodMonth,
            HbPeriod.Kind.CurrentQuarter or HbPeriod.Kind.PreviousQuarter or HbPeriod.Kind.QuarterBeforeLast => HbIcons.PeriodQuarter,
            _ => HbIcons.PeriodYear
        };

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var period = new HbPeriod { PeriodKind = _kind };
            switch (node)
            {
                case ReportsNode r:
                    r.Period = period;
                    break;
                case OlapReportsNode o:
                    o.Period = period;
                    break;
            }

            tree.Refresh(node);
        }
    }

    public sealed class CustomPeriodCommand : HbTreeNodeCommand
    {
        public override string Name => HbText.Get(HbKeys.Tree.Period.CustomMenu);

        public override string ImageKey => HbIcons.PeriodCustom;

        public override void Invoke(IHbTree tree, IHbTreeNode node)
        {
            var current = node switch
            {
                ReportsNode r => r.Period,
                OlapReportsNode o => o.Period,
                _ => new HbPeriod()
            };

            using var dialog = new HbPeriodDialog(current, custom: true);
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            switch (node)
            {
                case ReportsNode r:
                    r.Period = dialog.SelectedPeriod;
                    break;
                case OlapReportsNode o:
                    o.Period = dialog.SelectedPeriod;
                    break;
            }

            tree.Refresh(node);
        }
    }

    internal static class PeriodCommandHelper
    {
        public static string LabelFor(HbPeriod.Kind kind) => kind switch
        {
            HbPeriod.Kind.CurrentDay or HbPeriod.Kind.PreviousDay or HbPeriod.Kind.DayBeforeYesterday => HbText.Get(HbKeys.Olap.Field.Day),
            HbPeriod.Kind.CurrentMonth or HbPeriod.Kind.PreviousMonth or HbPeriod.Kind.MonthBeforeLast => HbText.Get(HbKeys.Olap.Field.Month),
            HbPeriod.Kind.CurrentQuarter or HbPeriod.Kind.PreviousQuarter or HbPeriod.Kind.QuarterBeforeLast => HbText.Get(HbKeys.Olap.Field.Quarter),
            _ => HbText.Get(HbKeys.Olap.Field.Year)
        };
    }
}
