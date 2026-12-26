using HB.Application;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    [Collection(ThemeTestCollection.Name)]
    public sealed class AccountPropertiesNodeTests
    {
        [Fact]
        public void ExpensePropertiesRoot_BuildsGroupsArticlesAndUngrouped()
        {
            var service = new FakeAccountsService();
            service.Add(new Account { Id = 1, Code = "20.1", Name = "Food", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            service.Add(new Account { Id = 2, Code = "20.1.1", Name = "Bread", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 1 });
            service.Add(new Account { Id = 3, Code = "G3", Name = "Other", Kind = AccountKind.Article, Domain = AccountDomain.Expense });
            service.Add(new Account { Id = 4, Code = "20.2", Name = "Transport", Kind = AccountKind.Group, Domain = AccountDomain.Expense });

            var root = new ExpensePropertiesRootNode("work", "Расходы", service);
            Assert.Equal("Расходы", root.Name);
            Assert.Equal(AccountDomain.Expense, root.Domain);
            Assert.Contains(root.Commands, c => c is AddExpenseGroupPropertyCommand);
            Assert.Contains(root.Commands, c => c is RefreshCommand);

            var children = root.GetChildren().ToList();
            Assert.Equal(3, children.Count);
            var food = Assert.IsType<ExpenseGroupPropertyNode>(children[0]);
            Assert.Equal("Food", food.Name);
            Assert.Contains(food.Commands, c => c is AddExpenseArticlePropertyCommand);
            Assert.Contains(food.Commands, c => c is RenameAccountPropertyCommand);
            Assert.Contains(food.Commands, c => c is DeleteAccountPropertyCommand);
            Assert.Contains(food.Commands, c => c is RefreshCommand);

            var breads = Assert.IsType<ExpenseArticlePropertyNode>(Assert.Single(food.GetChildren()));
            Assert.Equal("Bread", breads.Name);
            Assert.Contains(breads.Commands, c => c is RenameAccountPropertyCommand);
            Assert.Contains(breads.Commands, c => c is MoveExpenseArticlePropertyCommand);
            Assert.Contains(breads.Commands, c => c is MergeExpenseArticlePropertyCommand);
            Assert.Contains(breads.Commands, c => c is DeleteAccountPropertyCommand);
            var move = breads.Commands.OfType<MoveExpenseArticlePropertyCommand>().Single();
            Assert.Equal("Переместить в группу…", move.Name);
            Assert.Equal(HbIcons.Move, move.ImageKey);
            var merge = breads.Commands.OfType<MergeExpenseArticlePropertyCommand>().Single();
            Assert.Equal("Объединить…", merge.Name);
            Assert.Equal(HbIcons.Merge, merge.ImageKey);
            Assert.DoesNotContain(food.Commands, c => c is MoveExpenseArticlePropertyCommand or MergeExpenseArticlePropertyCommand);
            Assert.DoesNotContain(root.Commands, c => c is MoveExpenseArticlePropertyCommand or MergeExpenseArticlePropertyCommand);

            var transport = Assert.IsType<ExpenseGroupPropertyNode>(children[1]);
            Assert.Equal("Transport", transport.Name);
            Assert.Empty(transport.GetChildren());

            var ungrouped = Assert.IsType<UngroupedExpensesPropertyNode>(children[2]);
            Assert.Equal("Без группы", ungrouped.Name);
            Assert.Equal("Добавить группу…", root.Commands.OfType<AddExpenseGroupPropertyCommand>().Single().Name);
            var article = Assert.IsType<ExpenseArticlePropertyNode>(Assert.Single(ungrouped.GetChildren()));
            Assert.Equal("Other", article.Name);
            Assert.Contains(article.Commands, c => c is MoveExpenseArticlePropertyCommand);
            Assert.Contains(article.Commands, c => c is MergeExpenseArticlePropertyCommand);
        }

        [Fact]
        public void ExpensePropertiesRoot_BuildsNestedHierarchyByNameAndToggleHidden()
        {
            var service = new FakeAccountsService();
            service.Add(new Account { Id = 1, Code = "20", Name = "расходы", Kind = AccountKind.Group, Domain = AccountDomain.Expense });
            service.Add(new Account { Id = 2, Code = "20.10", Name = "продукты питания", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = 1 });
            service.Add(new Account { Id = 3, Code = "20.10.2", Name = "молоко", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 });
            service.Add(new Account { Id = 4, Code = "20.10.1", Name = "авокадо", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 });
            service.Add(new Account { Id = 5, Code = "20.10.3", Name = ".орехи", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 });
            service.Add(new Account { Id = 6, Code = "21", Name = "Транспорт", Kind = AccountKind.Group, Domain = AccountDomain.Expense });

            var root = new ExpensePropertiesRootNode("work", "Расходы", service);
            var top = root.GetChildren().Cast<ExpenseGroupPropertyNode>().ToList();
            Assert.Equal(new[] { "расходы", "Транспорт" }, top.Select(n => n.Name));
            Assert.DoesNotContain(top[0].Commands, c => c is ToggleHiddenAccountPropertyCommand);
            Assert.DoesNotContain(top[0].Commands, c => c is AddExpenseArticlePropertyCommand);
            Assert.DoesNotContain(top[1].Commands, c => c is AddExpenseArticlePropertyCommand);

            var food = Assert.IsType<ExpenseGroupPropertyNode>(Assert.Single(top[0].GetChildren()));
            Assert.Equal("продукты питания", food.Name);
            Assert.Contains(food.Commands, c => c is AddExpenseArticlePropertyCommand);
            var toggleGroup = Assert.Single(food.Commands.OfType<ToggleHiddenAccountPropertyCommand>());
            Assert.Equal("Скрыть", toggleGroup.Name);
            Assert.Equal(HbIcons.Disable, toggleGroup.ImageKey);

            var children = food.GetChildren().Cast<ExpenseArticlePropertyNode>().ToList();
            Assert.Equal(new[] { ".орехи", "авокадо", "молоко" }, children.Select(n => n.Name));
            var hidden = Assert.Single(children[0].Commands.OfType<ToggleHiddenAccountPropertyCommand>());
            Assert.Equal("Показать", hidden.Name);
            Assert.Equal(HbIcons.Enable, hidden.ImageKey);
            var visible = Assert.Single(children[1].Commands.OfType<ToggleHiddenAccountPropertyCommand>());
            Assert.Equal("Скрыть", visible.Name);
            Assert.Equal(HbIcons.Disable, visible.ImageKey);
        }

        [Fact]
        public void ProfitAndDepositRoots_BuildChildrenAndCommands()
        {
            var service = new FakeAccountsService();
            service.Add(new Account { Id = 1, Code = "30", Name = "Income", Kind = AccountKind.Group, Domain = AccountDomain.Profit });
            service.Add(new Account { Id = 2, Code = "30.1", Name = "Salary", Kind = AccountKind.Article, Domain = AccountDomain.Profit, ParentAccountId = 1 });
            service.Add(new Account { Id = 3, Code = "3.1", Name = "Deposit", Kind = AccountKind.Article, Domain = AccountDomain.Deposit });

            var profitRoot = new ProfitPropertiesRootNode("work", "Доходы", service);
            Assert.Equal("Доходы", profitRoot.Name);
            Assert.Contains(profitRoot.Commands, c => c is AddProfitPropertyCommand);
            var profitGroup = Assert.IsType<AccountReadOnlyGroupPropertyNode>(Assert.Single(profitRoot.GetChildren()));
            Assert.Equal("Income", profitGroup.Name);
            Assert.Equal("Добавить доход…", profitRoot.Commands.OfType<AddProfitPropertyCommand>().Single().Name);
            Assert.Equal(HbIcons.Refresh, Assert.Single(profitGroup.Commands).ImageKey);
            var salary = Assert.IsType<ProfitPropertyNode>(Assert.Single(profitGroup.GetChildren()));
            Assert.Contains(salary.Commands, c => c is RenameAccountPropertyCommand);
            Assert.Contains(salary.Commands, c => c is DeleteAccountPropertyCommand);

            var depositRoot = new DepositPropertiesRootNode("work", "Депозиты", service);
            Assert.Equal("Депозиты", depositRoot.Name);
            Assert.Contains(depositRoot.Commands, c => c is AddDepositPropertyCommand);
            var deposit = Assert.IsType<DepositPropertyNode>(Assert.Single(depositRoot.GetChildren()));
            Assert.Equal("Deposit", deposit.Name);
            Assert.Equal(HbIcons.DepositItem, deposit.ImageKey);
            Assert.Contains(deposit.Commands, c => c is ToggleHiddenAccountPropertyCommand);
        }

        [Fact]
        public void CurrencyRoot_BuildsReadOnlyGroupsAndCurrencyCommands()
        {
            var service = new FakeAccountsService();
            service.Add(new Account { Id = 1, Code = "1", Name = "Базовая валюта", Kind = AccountKind.Group, Domain = AccountDomain.Currency });
            service.Add(new Account { Id = 2, Code = "1.1", Name = "Белорусский рубль", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "BYN", ParentAccountId = 1 });
            service.Add(new Account { Id = 3, Code = "2", Name = "Иностранная валюта", Kind = AccountKind.Group, Domain = AccountDomain.Currency });
            service.Add(new Account { Id = 4, Code = "2.1", Name = "Доллар США", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "USD", ParentAccountId = 3 });
            service.Add(new Account { Id = 5, Code = "2.2", Name = "Без кода", Kind = AccountKind.Article, Domain = AccountDomain.Currency, ParentAccountId = 3 });

            var root = new CurrencyPropertiesRootNode("work", "Валютные операции", service);
            Assert.Equal("Валютные операции", root.Name);
            Assert.Contains(root.Commands, c => c is AddCurrencyPropertyCommand);

            var groups = root.GetChildren().Cast<AccountReadOnlyGroupPropertyNode>().ToList();
            Assert.Equal(new[] { "Базовая валюта", "Иностранная валюта" }, groups.Select(g => g.Name));
            Assert.Single(groups[0].Commands);
            Assert.IsType<RefreshCommand>(groups[0].Commands.Single());

            var baseCurrency = Assert.IsType<CurrencyPropertyNode>(Assert.Single(groups[0].GetChildren()));
            Assert.Equal("BYN", baseCurrency.Value);
            Assert.False(baseCurrency.CanDelete);
            Assert.Contains(baseCurrency.Commands, c => c is EditCurrencyPropertyCommand);
            Assert.Contains(baseCurrency.Commands, c => c is ToggleHiddenAccountPropertyCommand);

            var foreign = groups[1].GetChildren().Cast<CurrencyPropertyNode>().ToList();
            Assert.Equal(new[] { "(нет кода)", "USD" }, foreign.OrderBy(c => c.Value).Select(c => c.Value));
            var usd = foreign.Single(c => c.Account.Code == "2.1");
            Assert.True(usd.CanDelete);
            Assert.Contains(usd.Commands, c => c is EditCurrencyPropertyCommand);
            Assert.Contains(usd.Commands, c => c is ToggleHiddenAccountPropertyCommand);
            Assert.Contains(usd.Commands, c => c is DeleteAccountPropertyCommand);
        }

        [Fact]
        public void LiabilityRoot_BuildsFixedGroupsAndCounterparties()
        {
            var service = new FakeAccountsService();
            service.Add(new Account { Id = 1, Code = "6.1", Name = "Debtor", Kind = AccountKind.Article, Domain = AccountDomain.Liability });
            service.Add(new Account { Id = 2, Code = "7.1", Name = "Creditor", Kind = AccountKind.Article, Domain = AccountDomain.Liability });

            var root = new LiabilityPropertiesRootNode("work", "Обязательства", service);
            Assert.Equal("Обязательства", root.Name);
            Assert.IsType<RefreshCommand>(Assert.Single(root.Commands));

            var groups = root.GetChildren().Cast<LiabilityKindPropertyNode>().ToList();
            Assert.Equal(new[] { "Должники", "Кредиторы" }, groups.Select(g => g.Name));
            Assert.Equal(new[] { "6", "7" }, groups.Select(g => g.GroupCode));
            Assert.All(groups, g =>
            {
                Assert.Contains(g.Commands, c => c is AddLiabilityCounterpartyPropertyCommand);
                Assert.Contains(g.Commands, c => c is RefreshCommand);
            });

            var debtor = Assert.IsType<LiabilityCounterpartyPropertyNode>(Assert.Single(groups[0].GetChildren()));
            Assert.Equal("Debtor", debtor.Name);
            Assert.Equal(HbIcons.Debtor, debtor.ImageKey);
            Assert.Contains(debtor.Commands, c => c is RenameAccountPropertyCommand);
            Assert.Contains(debtor.Commands, c => c is ToggleHiddenAccountPropertyCommand);
            Assert.Contains(debtor.Commands, c => c is DeleteAccountPropertyCommand);
            var creditor = Assert.IsType<LiabilityCounterpartyPropertyNode>(Assert.Single(groups[1].GetChildren()));
            Assert.Equal("Creditor", creditor.Name);
            Assert.Equal(HbIcons.Creditor, creditor.ImageKey);
            Assert.NotEqual(debtor.ImageKey, creditor.ImageKey);
        }

        [Fact]
        public void BranchNodes_ExposePropertiesCommandAndMenuItem()
        {
            var branches = new OperationsBranchNode[]
            {
                new ExpensesNode("work"),
                new ProfitsNode("work"),
                new CurrencyOperationsNode("work"),
                new DepositsNode("work"),
                new LiabilitiesNode("work")
            };

            foreach (var branch in branches)
            {
                var command = Assert.Single(branch.Commands.OfType<OpenPropertiesCommand>());
                Assert.Equal("Свойства", command.Name);
                Assert.Equal(HbIcons.Properties, command.ImageKey);
                using var tree = new HbTreeControl();
                using var menu = tree.BuildContextMenu(branch);
                Assert.Contains(menu.Items.OfType<ToolStripMenuItem>(), i => i.Text == "Свойства" && i.Image is not null);
            }
        }

        [Fact]
        public void ToggleHidden_PreservesExpansionAndSelection()
        {
            RunSta(() =>
            {
                var notifier = new FakeNotifier();
                var service = new FakeAccountsService(notifier);
                service.Add(new Account { Id = 1, Code = "2", Name = "валюта", Kind = AccountKind.Group, Domain = AccountDomain.Currency });
                service.Add(new Account { Id = 2, Code = "2.6", Name = "WMZ", Kind = AccountKind.Article, Domain = AccountDomain.Currency, CurrencyCode = "WMZ", ParentAccountId = 1 });

                using var factory = new StubSessionFactory(service, notifier);
                using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                using var tree = new HbTreeControl();
                tree.CreateControl();
                var root = new CurrencyPropertiesRootNode("work", "Валютные операции", service);
                tree.LoadTree(context, root);

                var group = Assert.IsType<AccountReadOnlyGroupPropertyNode>(Assert.Single(tree.GetVisibleChildren(root)));
                tree.Expand(group);
                var node = Assert.IsType<CurrencyPropertyNode>(Assert.Single(tree.GetVisibleChildren(group)));
                tree.SelectNode(node);
                Assert.Same(node, tree.SelectedNode);

                new ToggleHiddenAccountPropertyCommand(node).Invoke(tree, node);

                Assert.Equal(".WMZ", service.GetAccountAsync(2).GetAwaiter().GetResult()!.Name);
                var selected = Assert.IsType<CurrencyPropertyNode>(tree.SelectedNode);
                Assert.Equal(".WMZ", selected.Name);
                Assert.Equal(2, selected.Account.Id);
                var visibleGroup = Assert.IsType<AccountReadOnlyGroupPropertyNode>(Assert.Single(tree.GetVisibleChildren(root)));
                var visibleNode = Assert.IsType<CurrencyPropertyNode>(Assert.Single(tree.GetVisibleChildren(visibleGroup)));
                Assert.Equal(".WMZ", visibleNode.Name);
                Assert.Same(visibleNode, tree.SelectedNode);

                new ToggleHiddenAccountPropertyCommand(visibleNode).Invoke(tree, visibleNode);
                var shown = Assert.IsType<CurrencyPropertyNode>(tree.SelectedNode);
                Assert.Equal("WMZ", shown.Name);
                Assert.Equal(2, shown.Account.Id);
            });
        }

        [Fact]
        public void OpenPropertiesCommand_OpensRootWithSameNameAndDomain()
        {
            RunSta(() =>
            {
                var service = new FakeAccountsService();
                using var factory = new StubSessionFactory(service);
                using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                var dock = new CapturingDockService();
                using var tree = new HbTreeControl(dock);
                tree.LoadTree(context, new RootStub());

                var cases = new (string Name, AccountDomain Domain, Type RootType)[]
                {
                    ("Расходы", AccountDomain.Expense, typeof(ExpensePropertiesRootNode)),
                    ("Доходы", AccountDomain.Profit, typeof(ProfitPropertiesRootNode)),
                    ("Валютные операции", AccountDomain.Currency, typeof(CurrencyPropertiesRootNode)),
                    ("Депозиты", AccountDomain.Deposit, typeof(DepositPropertiesRootNode)),
                    ("Обязательства", AccountDomain.Liability, typeof(LiabilityPropertiesRootNode))
                };

                foreach (var (name, domain, rootType) in cases)
                {
                    var branch = new TestBranchNode("work", name) { Context = context };
                    new OpenPropertiesCommand(name, domain).Invoke(tree, branch);
                    Assert.IsType(rootType, dock.Opened);
                    var root = Assert.IsAssignableFrom<AccountPropertiesRootNode>(dock.Opened);
                    Assert.Equal(name, root.Name);
                    Assert.Equal(name, root.Title);
                    Assert.Equal(domain, root.Domain);
                }
            });
        }

        [Fact]
        public void CurrencyPropertyDialog_ValidatesInput()
        {
            RunSta(() =>
            {
                using var dialog = new CurrencyPropertyDialog("Валюта", "Доллар США", "usd");
                var name = Assert.Single(dialog.Controls.OfType<TextBox>(), t => t.AccessibleName == "Название валюты");
                var code = Assert.Single(dialog.Controls.OfType<TextBox>(), t => t.AccessibleName == "Код валюты");
                var ok = Assert.Single(dialog.Controls.OfType<Button>(), b => b.AccessibleName == "OK");

                Assert.Equal("Доллар США", name.Text);
                Assert.Equal("USD", code.Text);
                Assert.Same(ok, dialog.AcceptButton);
                Assert.True(ok.Enabled);
                Assert.True(dialog.IsValidInput);
                Assert.Equal("Доллар США", dialog.CurrencyName);
                Assert.Equal("USD", dialog.CurrencyCode);

                code.Text = "US";
                Assert.False(dialog.IsValidInput);
                Assert.False(ok.Enabled);

                code.Text = "U1D";
                Assert.False(dialog.IsValidInput);
                Assert.False(ok.Enabled);

                code.Text = "eur";
                name.Text = "Евро";
                Assert.True(dialog.IsValidInput);
                Assert.True(ok.Enabled);
                Assert.Equal("EUR", dialog.CurrencyCode);

                name.Text = ".hidden";
                Assert.False(dialog.IsValidInput);
                Assert.False(ok.Enabled);
            });
        }

        [Fact]
        public void ExpenseTargetsAndDialogs_FilterAndValidate()
        {
            RunSta(() =>
            {
                var accounts = new List<Account>
                {
                    new() { Id = 1, Code = "20.1", Name = "Food", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                    new() { Id = 2, Code = "20.1.1", Name = "Nested", Kind = AccountKind.Group, Domain = AccountDomain.Expense, ParentAccountId = 1 },
                    new() { Id = 3, Code = "20.2", Name = "Home", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                    new() { Id = 4, Code = "G3", Name = "Hidden", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                    new() { Id = 5, Code = "21", Name = "Legacy", Kind = AccountKind.Group, Domain = AccountDomain.Expense },
                    new() { Id = 10, Code = "20.1.1.1", Name = "Coffee", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 },
                    new() { Id = 11, Code = "20.1.1.2", Name = "Tea", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 },
                    new() { Id = 12, Code = "20.1.1.3", Name = ".Old", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 2 },
                    new() { Id = 13, Code = "G3.1", Name = "Coffee", Kind = AccountKind.Article, Domain = AccountDomain.Expense, ParentAccountId = 4 }
                };
                accounts[3].Name = ".Hidden";

                var source = accounts.Single(a => a.Id == 10);
                var mergeTargets = ExpensePropertyTargets.BuildMergeTargets(source, accounts);
                Assert.Equal(2, mergeTargets.Count);
                Assert.Equal("Tea — Food / Nested", mergeTargets.Single(t => t.Account.Id == 11).Display);
                Assert.Equal("Coffee — .Hidden", mergeTargets.Single(t => t.Account.Id == 13).Display);
                Assert.DoesNotContain(mergeTargets, t => t.Account.Id == source.Id);
                Assert.DoesNotContain(mergeTargets, t => t.Account.Name == ".Old");

                var moveTargets = ExpensePropertyTargets.BuildMoveTargets(source, accounts);
                Assert.DoesNotContain(moveTargets, t => t.Group.Id == 2);
                Assert.DoesNotContain(moveTargets, t => t.Group.Id == 4);
                Assert.DoesNotContain(moveTargets, t => t.Group.Id == 5);
                Assert.Contains(moveTargets, t => t.Group.Id == 1);
                Assert.Contains(moveTargets, t => t.Group.Id == 3);
                Assert.Equal("Food / Nested", ExpensePropertyTargets.GroupPath(accounts, 2));

                using var mergeDialog = new ExpenseMergeDialog(source, ExpensePropertyTargets.GroupPath(accounts, source.ParentAccountId), mergeTargets);
                var destination = Assert.Single(mergeDialog.Controls.OfType<ComboBox>(), c => c.AccessibleName == "Целевая статья");
                var mergeOk = Assert.Single(mergeDialog.Controls.OfType<Button>(), b => b.AccessibleName == "OK");
                var sourceText = Assert.Single(mergeDialog.Controls.OfType<TextBox>(), t => t.AccessibleName == "Исходная статья");
                var mergeCancel = Assert.Single(mergeDialog.Controls.OfType<Button>(), b => b.AccessibleName == "Отмена");
                Assert.Equal("Coffee — Food / Nested", sourceText.Text);
                Assert.Same(mergeOk, mergeDialog.AcceptButton);
                Assert.Same(destination, mergeDialog.ActiveControl);
                Assert.Equal(mergeOk.Size, mergeCancel.Size);
                Assert.Equal(mergeOk.Top, mergeCancel.Top);
                Assert.True(mergeOk.Left < mergeCancel.Left);
                Assert.False(mergeDialog.IsValidInput);
                Assert.False(mergeOk.Enabled);
                destination.SelectedIndex = 0;
                Assert.True(mergeDialog.IsValidInput);
                Assert.True(mergeOk.Enabled);
                Assert.NotNull(mergeDialog.SelectedDestination);
                var firstTarget = mergeDialog.SelectedDestination!.Id;
                destination.SelectedIndex = 1;
                Assert.NotEqual(firstTarget, mergeDialog.SelectedDestination?.Id);

                Assert.Equal(ComboBoxStyle.DropDown, destination.DropDownStyle);
                Assert.Equal(AutoCompleteMode.SuggestAppend, destination.AutoCompleteMode);
                destination.Text = "tea";
                Assert.Equal("tea", destination.Text);
                Assert.Equal(11, mergeDialog.SelectedDestination?.Id);

                using var moveDialog = new ExpenseMoveDialog(source, ExpensePropertyTargets.GroupPath(accounts, source.ParentAccountId), moveTargets);
                var group = Assert.Single(moveDialog.Controls.OfType<ComboBox>(), c => c.AccessibleName == "Целевая группа");
                var moveOk = Assert.Single(moveDialog.Controls.OfType<Button>(), b => b.AccessibleName == "OK");
                var moveCancel = Assert.Single(moveDialog.Controls.OfType<Button>(), b => b.AccessibleName == "Отмена");
                Assert.Same(moveOk, moveDialog.AcceptButton);
                Assert.Same(group, moveDialog.ActiveControl);
                Assert.Equal(moveOk.Size, moveCancel.Size);
                Assert.Equal(moveOk.Top, moveCancel.Top);
                Assert.True(moveOk.Left < moveCancel.Left);
                Assert.False(moveDialog.IsValidInput);
                Assert.False(moveOk.Enabled);
                group.SelectedIndex = 0;
                Assert.True(moveDialog.IsValidInput);
                Assert.True(moveOk.Enabled);
                Assert.Equal(1, moveDialog.SelectedGroup?.Id);

                Assert.Equal(ComboBoxStyle.DropDown, group.DropDownStyle);
                Assert.Equal(AutoCompleteMode.SuggestAppend, group.AutoCompleteMode);
                group.Text = "me";
                Assert.Equal("me", group.Text);
                Assert.Equal(3, moveDialog.SelectedGroup?.Id);
            });
        }

        private static readonly object InitGate = new();
        private static bool _initialized;

        private static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    lock (InitGate)
                    {
                        if (!_initialized)
                        {
                            System.Windows.Forms.Application.EnableVisualStyles();
                            _initialized = true;
                        }
                    }

                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error is not null)
            {
                throw new Exception("STA test failed: " + error.Message, error);
            }
        }

        private sealed class RootStub : HbTreeNode
        {
            public override string Name => "root";
        }

        private sealed class TestBranchNode : TablespaceChildNode
        {
            private readonly string _name;

            public TestBranchNode(string tablespace, string name) : base(tablespace)
            {
                _name = name;
            }

            public override string Name => _name;
        }

        private sealed class CapturingDockService : IHbDockService
        {
            public IHbTreeNode? Opened { get; private set; }

            public void OpenNode(IHbTreeNode node, IHbTreeContext context)
            {
                Opened = node;
            }
        }

        private sealed class FakeNotifier : IHbDataChangeNotifier
        {
            public event EventHandler<HbDataChangeEventArgs>? Changed;

            public void Notify(HbDataChangeKind kind) => Changed?.Invoke(this, new HbDataChangeEventArgs(kind));
        }

        private sealed class FakeAccountsService : IAccountsService
        {
            private readonly List<Account> _accounts = new();
            private readonly IHbDataChangeNotifier? _notifier;

            public FakeAccountsService(IHbDataChangeNotifier? notifier = null)
            {
                _notifier = notifier;
            }

            public void Add(Account account)
            {
                _accounts.Add(account);
            }

            public Task<IReadOnlyList<Account>> GetAccountsAsync()
                => Task.FromResult<IReadOnlyList<Account>>(_accounts.ToList());

            public Task<int> AddAccountAsync(Account account)
            {
                account.Id = _accounts.Count == 0 ? 1 : _accounts.Max(a => a.Id) + 1;
                _accounts.Add(account);
                _notifier?.Notify(HbDataChangeKind.Accounts);
                return Task.FromResult(account.Id);
            }

            public Task<Account?> GetAccountAsync(int id)
                => Task.FromResult(_accounts.FirstOrDefault(a => a.Id == id));

            public Task UpdateAccountAsync(Account account)
            {
                var index = _accounts.FindIndex(a => a.Id == account.Id);
                if (index >= 0)
                {
                    _accounts[index] = account;
                }

                _notifier?.Notify(HbDataChangeKind.Accounts);
                return Task.CompletedTask;
            }

            public Task DeleteAccountAsync(int id)
            {
                _accounts.RemoveAll(a => a.Id == id);
                _notifier?.Notify(HbDataChangeKind.Accounts);
                return Task.CompletedTask;
            }

            public Task<int> MergeExpenseArticlesAsync(int sourceAccountId, int destinationAccountId)
            {
                var source = _accounts.FirstOrDefault(a => a.Id == sourceAccountId)
                    ?? throw new HbException("Счёт не найден.");
                var destination = _accounts.FirstOrDefault(a => a.Id == destinationAccountId)
                    ?? throw new HbException("Счёт не найден.");
                if (source.Domain != AccountDomain.Expense || source.Kind != AccountKind.Article
                    || destination.Domain != AccountDomain.Expense || destination.Kind != AccountKind.Article)
                {
                    throw new HbException("Объединять можно только статьи расходов.");
                }

                _accounts.RemoveAll(a => a.Id == sourceAccountId);
                _notifier?.Notify(HbDataChangeKind.Accounts);
                _notifier?.Notify(HbDataChangeKind.Transactions);
                return Task.FromResult(0);
            }

            public Task MoveExpenseArticleAsync(int articleAccountId, int targetGroupId)
            {
                var article = _accounts.FirstOrDefault(a => a.Id == articleAccountId)
                    ?? throw new HbException("Счёт не найден.");
                var target = _accounts.FirstOrDefault(a => a.Id == targetGroupId)
                    ?? throw new HbException("Группа не найдена.");
                if (article.Domain != AccountDomain.Expense || article.Kind != AccountKind.Article)
                {
                    throw new HbException("Перемещать можно только статьи расходов.");
                }

                if (target.Domain != AccountDomain.Expense || target.Kind != AccountKind.Group)
                {
                    throw new HbException("Целевой счёт должен быть группой расходов.");
                }

                if (_accounts.Any(a => a.Id != article.Id
                    && a.Domain == AccountDomain.Expense
                    && a.Kind == AccountKind.Article
                    && a.ParentAccountId == target.Id
                    && string.Equals(a.Name, article.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new HbException("Статья с таким наименованием уже существует в выбранной группе.");
                }

                article.ParentAccountId = target.Id;
                article.Code = ExpenseAccountCodes.NextArticleCode(_accounts, target);
                _notifier?.Notify(HbDataChangeKind.Accounts);
                return Task.CompletedTask;
            }
        }

        private sealed class StubSessionFactory : IHbSessionFactory
        {
            private readonly IAccountsService _accounts;
            private readonly IHbDataChangeNotifier? _notifier;

            public StubSessionFactory(IAccountsService accounts, IHbDataChangeNotifier? notifier = null)
            {
                _accounts = accounts;
                _notifier = notifier;
            }

            public IHbSession Open(string userName, string password, string tablespace)
                => new StubSession(_accounts, _notifier);

            public IHbSession OpenTrusted(string userName, string tablespace)
                => new StubSession(_accounts, _notifier);

            public LoginInfo Login(string userName, string password)
                => new() { Roles = new List<string>(), Tablespaces = new List<string> { "work" } };

            public object GetSystemService(Type serviceType)
                => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }

        private sealed class StubSession : IHbSession
        {
            private readonly IAccountsService _accounts;
            private readonly IHbDataChangeNotifier? _notifier;

            public StubSession(IAccountsService accounts, IHbDataChangeNotifier? notifier)
            {
                _accounts = accounts;
                _notifier = notifier;
            }

            public object GetService(Type serviceType)
            {
                if (serviceType == typeof(IAccountsService))
                {
                    return _accounts;
                }

                if (serviceType == typeof(IHbDataChangeNotifier) && _notifier is not null)
                {
                    return _notifier;
                }

                throw new NotSupportedException();
            }

            public void Dispose()
            {
            }
        }
    }
}
