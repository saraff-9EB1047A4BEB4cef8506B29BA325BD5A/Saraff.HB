using System.Drawing;
using System.Globalization;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Theming;
using HB.Contracts;
using HB.Domain;
using HB.Localization;
using Xunit;

namespace HB.Client.Tree.Tests
{
    [Collection(ThemeTestCollection.Name)]
    public sealed class LocalizationTests
    {
        private sealed class CultureScope : IDisposable
        {
            private readonly CultureInfo _ui = CultureInfo.CurrentUICulture;
            private readonly CultureInfo _format = CultureInfo.CurrentCulture;

            public CultureScope(string ui, string? format = null)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(ui);
                if (format is not null)
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(format);
                }
            }

            public void Dispose()
            {
                CultureInfo.CurrentUICulture = _ui;
                CultureInfo.CurrentCulture = _format;
            }
        }

        private static Account Account(int id, string code, string name, AccountDomain domain,
            AccountKind kind = AccountKind.Article, string? currencyCode = null, int? parentId = null) => new()
        {
            Id = id,
            Code = code,
            Name = name,
            Domain = domain,
            Kind = kind,
            CurrencyCode = currencyCode,
            ParentAccountId = parentId
        };

        private static IReadOnlyList<Account> SampleAccounts()
        {
            var group = Account(1, "10", "Food", AccountDomain.Expense, AccountKind.Group);
            var article = Account(2, "10.1", "Bread", AccountDomain.Expense, parentId: 1);
            var currency = Account(3, "2.1", "Dollar", AccountDomain.Currency, currencyCode: "USD");
            return new[] { group, article, currency };
        }

        private static IEnumerable<Control> AllControls(Control root)
        {
            foreach (Control control in root.Controls)
            {
                yield return control;
                foreach (var child in AllControls(control))
                {
                    yield return child;
                }
            }
        }

        private static T ByAccessible<T>(Control root, string accessibleName) where T : Control
            => Assert.Single(AllControls(root).OfType<T>().Where(c => c.AccessibleName == accessibleName));

        private static T ByText<T>(Control root, string text) where T : Control
            => Assert.Single(AllControls(root).OfType<T>().Where(c => c.Text == text));

        [Fact]
        public void ChangePasswordAndPeriodStrings_AreLocalized()
        {
            using (new CultureScope("ru-RU"))
            {
                Assert.Equal("Введите текущий пароль.", ChangePasswordDialog.Validate("", "", ""));
                Assert.Equal("Введите новый пароль.", ChangePasswordDialog.Validate("old", "", ""));
                Assert.Equal("Введённые пароли не совпадают.", ChangePasswordDialog.Validate("old", "new", "other"));
                Assert.Equal("текущий месяц", new HbPeriod { PeriodKind = HbPeriod.Kind.CurrentMonth }.ToString());
                using var dialog = new ChangePasswordDialog();
                Assert.Equal("Изменить пароль", dialog.Text);
                Assert.NotNull(ByAccessible<TextBox>(dialog, "Текущий пароль"));
                Assert.NotNull(ByAccessible<TextBox>(dialog, "Новый пароль"));
                Assert.NotNull(ByAccessible<TextBox>(dialog, "Подтверждение нового пароля"));
                Assert.NotNull(ByText<Button>(dialog, "ОК"));
                Assert.NotNull(ByText<Button>(dialog, "Отмена"));
            }

            using (new CultureScope("en-US"))
            {
                Assert.Equal("Enter the current password.", ChangePasswordDialog.Validate("", "", ""));
                Assert.Equal("Enter the new password.", ChangePasswordDialog.Validate("old", "", ""));
                Assert.Equal("The entered passwords do not match.", ChangePasswordDialog.Validate("old", "new", "other"));
                Assert.Equal("current month", new HbPeriod { PeriodKind = HbPeriod.Kind.CurrentMonth }.ToString());
                Assert.Equal("day before yesterday", new HbPeriod { PeriodKind = HbPeriod.Kind.DayBeforeYesterday }.ToString());
                using var dialog = new ChangePasswordDialog();
                Assert.Equal("Change password", dialog.Text);
                Assert.NotNull(ByAccessible<TextBox>(dialog, "Current password"));
                Assert.NotNull(ByAccessible<TextBox>(dialog, "New password"));
                Assert.NotNull(ByAccessible<TextBox>(dialog, "Confirm new password"));
                Assert.NotNull(ByText<Button>(dialog, "OK"));
                Assert.NotNull(ByText<Button>(dialog, "Cancel"));

                using var login = new TreeLoginForm(new ThemeSmokeTests.StubSessionFactory(), "admin", string.Empty);
                Assert.Equal("Sign in — HomeBuh 3.0", login.Text);
                Assert.NotNull(ByText<Label>(login, "User"));
                Assert.NotNull(ByText<Label>(login, "Password"));
                Assert.NotNull(ByText<Button>(login, "Sign in"));
                Assert.NotNull(ByText<Button>(login, "Cancel"));
            }
        }

        [Fact]
        public void Commands_AreLocalized()
        {
            using var scope = new CultureScope("en-US");
            Assert.Equal("Refresh", new RefreshCommand().Name);
            Assert.Equal("Add expense group", new AddAccountGroupCommand().Name);
            Assert.Equal("Add expense", new AddExpenseCommand().Name);
            Assert.Equal("Edit expense…", new EditExpenseCommand().Name);
            Assert.Equal("Delete expense…", new DeleteExpenseCommand().Name);
            Assert.Equal("Add income…", new AddProfitCommand().Name);
            Assert.Equal("Add currency operation…", new AddCurrencyOperationCommand().Name);
            Assert.Equal("Properties", new OpenPropertiesCommand("Properties", AccountDomain.Expense).Name);
            Assert.Equal("Add group…", new AddExpenseGroupPropertyCommand().Name);
            Assert.Equal("Create user", new CreateUserCommand().Name);
            Assert.Equal("Create tablespace", new CreateTablespaceCommand().Name);
            Assert.Equal("Period…", new PeriodCommand().Name);
            Assert.Equal("Detail level", new OlapDetailCommand(null).Name);
            Assert.Equal("by months", new OlapDetailCommand(HbOlapDetailLevel.Month).Name);
            Assert.Equal("Open in Excel…", new OpenOlapCommand().Name);
        }

        [Fact]
        public void Forms_AreLocalizedInEnglish()
        {
            ThemeSmokeTests.RunSta(() =>
            {
                using var scope = new CultureScope("en-US", "en-US");
                var accounts = SampleAccounts();

                using var expense = new AddExpenseForm(accounts, DateTime.Today, _ => null);
                Assert.Equal("Add expense", expense.Text);
                Assert.NotNull(ByText<Label>(expense, "Date"));
                Assert.NotNull(ByText<Label>(expense, "Expense category"));
                Assert.NotNull(ByText<Label>(expense, "Expense name"));
                Assert.NotNull(ByText<Label>(expense, "Amount"));
                Assert.NotNull(ByText<Label>(expense, "Currency"));
                Assert.NotNull(ByText<Button>(expense, "Find…"));
                Assert.NotNull(ByAccessible<Button>(expense, "Create: Expense category"));
                Assert.NotNull(ByAccessible<Button>(expense, "Create: Expense name"));
                Assert.NotNull(ByAccessible<Button>(expense, "Create: Currency"));
                var save = ByAccessible<Button>(expense, "Save");
                Assert.NotNull(ByText<Button>(expense, "More"));
                Assert.NotNull(ByText<Button>(expense, "Cancel"));

                Assert.False(save.Enabled);
                ByAccessible<ComboBox>(expense, "Expense name").Text = "Bread";
                ByAccessible<TextBox>(expense, "Amount").Text = "12.5";
                Assert.True(save.Enabled);

                using var profit = new AddProfitForm(accounts, DateTime.Today, null, _ => { },
                    (_, _) => throw new NotSupportedException());
                Assert.Equal("Add income", profit.Text);
                Assert.NotNull(ByText<Label>(profit, "Date"));
                Assert.NotNull(ByText<Label>(profit, "Income name"));
                Assert.NotNull(ByText<Label>(profit, "Amount"));
                Assert.NotNull(ByText<Label>(profit, "Currency"));
                Assert.NotNull(ByAccessible<Button>(profit, "Save"));
                Assert.NotNull(ByText<Button>(profit, "More"));
                Assert.NotNull(ByText<Button>(profit, "Cancel"));

                var oldBase = Account(10, "1.1", "Old ruble", AccountDomain.Currency, currencyCode: "BYR");
                var newBase = Account(11, "1.2", "New ruble", AccountDomain.Currency, currencyCode: "BYN");
                var usd = Account(12, "2.1", "Dollar", AccountDomain.Currency, currencyCode: "USD");
                using var currency = new CurrencyOperationForm(DateTime.Today, new[] { oldBase, newBase }, newBase,
                    new[] { usd }, null, _ => { }, (_, _) => throw new NotSupportedException());
                Assert.Equal("Add currency operation", currency.Text);
                Assert.NotNull(ByText<Label>(currency, "Date"));
                Assert.NotNull(ByText<Label>(currency, "Operation type"));
                Assert.NotNull(ByText<Label>(currency, "Give"));
                Assert.NotNull(ByText<Label>(currency, "Receive"));
                var kind = ByAccessible<ComboBox>(currency, "Operation type");
                Assert.Equal(new object[] { "Purchase", "Sale", "Conversion", "Denomination" }, kind.Items.Cast<object>().ToArray());
                kind.SelectedIndex = 3;
                Assert.Null(currency.Draft);
                Assert.Contains("two", currency.HintText, StringComparison.OrdinalIgnoreCase);
                ByAccessible<TextBox>(currency, "Give: amount").Text = "100";
                ByAccessible<TextBox>(currency, "Receive: amount").Text = "1";
                Assert.NotNull(currency.Draft);

                var deposit = Account(13, "3.1", "Main deposit", AccountDomain.Deposit);
                using var depositForm = new DepositOperationForm(new[] { deposit, oldBase, usd }, DateTime.Today, null,
                    _ => { }, (_, _) => throw new NotSupportedException());
                Assert.Equal("Add deposit operation", depositForm.Text);
                Assert.NotNull(ByText<Label>(depositForm, "Deposit"));
                Assert.NotNull(ByText<Label>(depositForm, "Operation kind"));
                var depositKind = ByAccessible<ComboBox>(depositForm, "Operation kind");
                Assert.Equal(new object[] { "Top-up", "Withdrawal", "Interest accrual" },
                    depositKind.Items.Cast<object>().Select(i => i.ToString()!).ToArray());

                var debtor = Account(14, "6.1", "Ivanov", AccountDomain.Liability);
                using var liability = new LiabilityOperationForm(new[] { debtor, oldBase, usd }, DateTime.Today, null,
                    _ => { }, (_, _, _) => throw new NotSupportedException());
                Assert.Equal("Add liability operation", liability.Text);
                Assert.NotNull(ByText<Label>(liability, "Operation"));
                Assert.NotNull(ByText<Label>(liability, "Counterparty"));
                var liabilityKind = ByAccessible<ComboBox>(liability, "Operation");
                Assert.Equal(new object[] { "Receivable", "Receivable repayment", "Payable", "Payable repayment" },
                    liabilityKind.Items.Cast<object>().Select(i => i.ToString()!).ToArray());

                using var period = new HbPeriodDialog(new HbPeriod());
                Assert.Equal("Report period", period.Text);
                Assert.NotNull(ByText<Label>(period, "From"));
                Assert.NotNull(ByText<Label>(period, "To"));
                Assert.NotNull(ByText<Button>(period, "Apply"));
                Assert.NotNull(ByText<Button>(period, "Cancel"));

                using var find = new HbExpenseFindDialog(accounts);
                Assert.Equal("Search", find.Text);
                Assert.NotNull(ByText<Label>(find, "Filter"));
                Assert.NotNull(ByText<Label>(find, "Expense category"));
                Assert.NotNull(ByText<Label>(find, "Name"));

                using var currencyDialog = new CurrencyPropertyDialog("New currency");
                Assert.Equal("New currency", currencyDialog.Text);
                Assert.NotNull(ByText<Label>(currencyDialog, "Name"));
                Assert.NotNull(ByText<Label>(currencyDialog, "Currency code"));
                Assert.NotNull(ByText<Button>(currencyDialog, "OK"));
                Assert.NotNull(ByText<Button>(currencyDialog, "Cancel"));

                using var membership = new MembershipDialog("Add to group", "Group",
                    new[] { new MembershipDialog.Option(1, "Group: Test") });
                Assert.Equal("Add to group", membership.Text);
                Assert.NotNull(ByText<Label>(membership, "Group"));
                Assert.NotNull(ByText<Button>(membership, "OK"));
                Assert.NotNull(ByText<Button>(membership, "Cancel"));

                using var acl = new AclGrantDialog(Array.Empty<AclGrantDialog.SubjectOption>(),
                    Array.Empty<AclGrantDialog.TablespaceOption>());
                Assert.Equal("Grant access", acl.Text);
                Assert.NotNull(ByText<Button>(acl, "OK"));
                Assert.NotNull(ByText<Button>(acl, "Cancel"));

                using var merge = new ExpenseMergeDialog(accounts[1], "Food",
                    new[] { new ExpenseArticleTarget(accounts[1], "Food", "Bread — Food") });
                Assert.Equal("Merge expense names", merge.Text);
                Assert.NotNull(ByText<Label>(merge, "Source item"));
                Assert.NotNull(ByText<Label>(merge, "Destination item"));
                Assert.NotNull(ByText<Button>(merge, "OK"));
                Assert.NotNull(ByText<Button>(merge, "Cancel"));

                using var move = new ExpenseMoveDialog(accounts[1], "Food",
                    new[] { new ExpenseGroupTarget(accounts[0], "Food", "Food") });
                Assert.Equal("Move item", move.Text);
                Assert.NotNull(ByText<Label>(move, "Item"));
                Assert.NotNull(ByText<Label>(move, "Current group"));
                Assert.NotNull(ByText<Label>(move, "New group"));
                Assert.NotNull(ByText<Button>(move, "OK"));
                Assert.NotNull(ByText<Button>(move, "Cancel"));
            });
        }

        [Fact]
        public void Forms_KeepRussianLabels()
        {
            ThemeSmokeTests.RunSta(() =>
            {
                using var scope = new CultureScope("ru-RU", "ru-RU");
                using var expense = new AddExpenseForm(SampleAccounts(), DateTime.Today, _ => null);
                Assert.Equal("Добавить расходную операцию", expense.Text);
                Assert.NotNull(ByText<Label>(expense, "Вид расхода"));
                Assert.NotNull(ByText<Label>(expense, "Название расхода"));
                Assert.NotNull(ByText<Label>(expense, "Затраты"));
                Assert.NotNull(ByText<Label>(expense, "Валюта"));
                Assert.NotNull(ByAccessible<Button>(expense, "Создать: Вид расхода"));
                Assert.NotNull(ByAccessible<Button>(expense, "Сохранить"));
                Assert.NotNull(ByText<Button>(expense, "Еще"));
                Assert.NotNull(ByText<Button>(expense, "Отмена"));
            });
        }

        [Fact]
        public void AmountFormatting_FollowsCurrentCultureNotUiLanguage()
        {
            using (new CultureScope("en-US", "ru-RU"))
            {
                Assert.Equal("1234,5", HbNumber.FormatAmount(1234.5m));
                Assert.True(HbNumber.TryParseAmount("12,5", out var comma));
                Assert.Equal(12.5m, comma);
                Assert.True(HbNumber.TryParseAmount("12.5", out var dot));
                Assert.Equal(12.5m, dot);
                Assert.False(HbNumber.TryParseAmount("0", out _));
                Assert.False(HbNumber.TryParseAmount("-1", out _));
                Assert.True(HbNumber.TryParseAmount("12.3456", out _));
                Assert.False(HbNumber.TryParseAmount("12.34567", out _));
            }

            using (new CultureScope("ru-RU", "en-US"))
            {
                Assert.Equal("1234.5", HbNumber.FormatAmount(1234.5m));
                Assert.True(HbNumber.TryParseAmount("12.5", out var dot));
                Assert.Equal(12.5m, dot);
                Assert.True(HbNumber.TryParseAmount("12,5", out var comma));
                Assert.Equal(12.5m, comma);
            }
        }

        [Fact]
        public void Forms_LayoutFitsInEnglish()
        {
            ThemeSmokeTests.RunSta(() =>
            {
                using var scope = new CultureScope("en-US", "en-US");
                var accounts = SampleAccounts();
                var oldBase = Account(10, "1.1", "Old ruble", AccountDomain.Currency, currencyCode: "BYR");
                var newBase = Account(11, "1.2", "New ruble", AccountDomain.Currency, currencyCode: "BYN");
                var deposit = Account(13, "3.1", "Main deposit", AccountDomain.Deposit);
                var debtor = Account(14, "6.1", "Ivanov", AccountDomain.Liability);

                var forms = new List<Form>
                {
                    new TreeLoginForm(new ThemeSmokeTests.StubSessionFactory(), "admin", string.Empty),
                    new ChangePasswordDialog(),
                    new HbPeriodDialog(new HbPeriod()),
                    new HbExpenseFindDialog(accounts),
                    new AddExpenseForm(accounts, DateTime.Today, _ => null),
                    new AddProfitForm(accounts, DateTime.Today, null, _ => { }, (_, _) => throw new NotSupportedException()),
                    new CurrencyOperationForm(DateTime.Today, new[] { oldBase, newBase }, newBase, new[] { accounts[2] }, null,
                        _ => { }, (_, _) => throw new NotSupportedException()),
                    new DepositOperationForm(new[] { deposit, oldBase, accounts[2] }, DateTime.Today, null, _ => { },
                        (_, _) => throw new NotSupportedException()),
                    new LiabilityOperationForm(new[] { debtor, oldBase, accounts[2] }, DateTime.Today, null, _ => { },
                        (_, _, _) => throw new NotSupportedException()),
                    new CurrencyPropertyDialog("New currency"),
                    new MembershipDialog("Add to group", "Group", new[] { new MembershipDialog.Option(1, "Group: Test") }),
                    new AclGrantDialog(Array.Empty<AclGrantDialog.SubjectOption>(), Array.Empty<AclGrantDialog.TablespaceOption>()),
                    new ExpenseMergeDialog(accounts[1], "Food", new[] { new ExpenseArticleTarget(accounts[1], "Food", "Bread — Food") }),
                    new ExpenseMoveDialog(accounts[1], "Food", new[] { new ExpenseGroupTarget(accounts[0], "Food", "Food") })
                };

                try
                {
                    foreach (var form in forms)
                    {
                        form.StartPosition = FormStartPosition.Manual;
                        form.Location = new Point(-4000, -4000);
                        form.ShowInTaskbar = false;
                        form.Show();
                        System.Windows.Forms.Application.DoEvents();
                        form.PerformLayout();
                        foreach (var control in AllControls(form))
                        {
                            if (!control.Visible || control.Parent is null)
                            {
                                continue;
                            }

                            var parentSize = control.Parent is Form parentForm ? parentForm.ClientSize : control.Parent.ClientSize;
                            Assert.True(control.Left >= 0 && control.Top >= 0,
                                $"{form.GetType().Name}: {control.GetType().Name} [{control.Text}] has negative location");
                            Assert.True(control.Right <= parentSize.Width + 1,
                                $"{form.GetType().Name}: {control.GetType().Name} [{control.Text}] overflows right ({control.Right} > {parentSize.Width})");
                            Assert.True(control.Bottom <= parentSize.Height + 1,
                                $"{form.GetType().Name}: {control.GetType().Name} [{control.Text}] overflows bottom ({control.Bottom} > {parentSize.Height})");

                            if (control is Label && !control.AutoSize)
                            {
                                var singleLine = control.GetPreferredSize(Size.Empty);
                                if (singleLine.Width > control.Width + 1)
                                {
                                    var wrapped = control.GetPreferredSize(new Size(control.Width, int.MaxValue));
                                    Assert.True(wrapped.Width <= control.Width + 1,
                                        $"{form.GetType().Name}: Label [{control.Text}] text is clipped horizontally ({wrapped.Width} > {control.Width})");
                                    Assert.True(wrapped.Height <= control.Height + 1,
                                        $"{form.GetType().Name}: Label [{control.Text}] text is clipped vertically ({wrapped.Height} > {control.Height})");
                                }
                            }
                            else if (control is Button && !control.AutoSize)
                            {
                                var preferred = control.GetPreferredSize(Size.Empty);
                                Assert.True(preferred.Width <= control.Width + 1,
                                    $"{form.GetType().Name}: Button [{control.Text}] text is clipped horizontally ({preferred.Width} > {control.Width})");
                            }
                        }
                    }
                }
                finally
                {
                    foreach (var form in forms)
                    {
                        form.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void TreeMainForm_RendersTreeStringsInEnglish()
        {
            ThemeSmokeTests.RunSta(() =>
            {
                var saved = CultureInfo.CurrentUICulture;
                try
                {
                    CultureInfo.CurrentUICulture = HbLocalization.EnglishCulture;
                    HbThemeManager.Apply(HbThemePreference.Light);
                    using var factory = new ThemeSmokeTests.StubSessionFactory();
                    using var context = new HbTreeContext(factory, "admin", string.Empty, factory.Login("admin", string.Empty));
                    using var form = new TreeMainForm(context, HbThemePreference.Light, null, HbLanguage.English)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-3000, -3000),
                        ShowInTaskbar = false
                    };
                    form.Show();
                    System.Windows.Forms.Application.DoEvents();

                    Assert.Equal("HomeBuh 3.0 — tree", form.Text);
                    using (new CultureScope("en-US"))
                    {
                        var root = new HB.Client.Tree.Nodes.RootNode { Context = context };
                        Assert.Equal("HomeBuh — admin", root.Name);
                    }
                }
                finally
                {
                    CultureInfo.CurrentUICulture = saved;
                    HbThemeManager.Apply(HbThemePreference.System);
                }
            });
        }
    }
}
