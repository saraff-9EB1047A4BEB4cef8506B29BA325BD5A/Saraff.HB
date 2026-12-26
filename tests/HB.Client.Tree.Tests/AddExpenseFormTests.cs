using System.Drawing;
using System.Globalization;
using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AddExpenseFormTests
    {
        [Fact]
        public void AddExpenseForm_AcceptsMathematicalExpressionsInAmount()
        {
            RunSta(() =>
            {
                using var scope = new CultureScope("ru-RU");
                var accounts = SampleAccounts();
                ExpenseDraft? saved = null;
                using var form = new AddExpenseForm(accounts, new DateTime(2026, 12, 26),
                    draft => { saved = draft; return null; });
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.ShowInTaskbar = false;
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                var article = ByAccessible<ComboBox>(form, "Название расхода");
                var amount = ByAccessible<TextBox>(form, "Затраты");
                var save = ByAccessible<Button>(form, "Сохранить");
                var more = ByAccessible<Button>(form, "Еще");

                article.Text = "Bread";
                amount.Text = "123*2";
                Assert.True(save.Enabled);
                Assert.True(more.Enabled);
                Assert.Equal(246m, form.Amount);

                amount.Text = "12+56-5";
                Assert.True(save.Enabled);
                Assert.Equal(63m, form.Amount);

                amount.Text = "1/0";
                Assert.False(save.Enabled);
                Assert.False(more.Enabled);
                Assert.Equal(0m, form.Amount);

                amount.Text = "(10+5)*2";
                Assert.True(save.Enabled);
                save.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.NotNull(saved);
                Assert.Equal(30m, saved!.Amount);
                Assert.Equal("Bread", saved.ArticleName);

                using var second = new AddExpenseForm(accounts, new DateTime(2026, 12, 26),
                    draft => { saved = draft; return null; });
                second.StartPosition = FormStartPosition.Manual;
                second.Location = new Point(-3000, -3000);
                second.ShowInTaskbar = false;
                second.Show();
                System.Windows.Forms.Application.DoEvents();
                ByAccessible<ComboBox>(second, "Название расхода").Text = "Bread";
                ByAccessible<TextBox>(second, "Затраты").Text = "12+56-5";
                ByAccessible<Button>(second, "Еще").PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.NotNull(saved);
                Assert.Equal(63m, saved!.Amount);
                Assert.Equal(string.Empty, ByAccessible<TextBox>(second, "Затраты").Text);
                Assert.False(second.IsDisposed);
            });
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

        [Fact]
        public void AddExpenseForm_ShowsOnlyKindSubaccountsAndKeepsEditGroup()
        {
            RunSta(() =>
            {
                using var scope = new CultureScope("ru-RU");
                var root = Account(1, "20", "расходы", AccountDomain.Expense, AccountKind.Group);
                var food = Account(2, "20.10", "Food", AccountDomain.Expense, AccountKind.Group, parentId: root.Id);
                var transport = Account(3, "20.20", "Transport", AccountDomain.Expense, AccountKind.Group, parentId: root.Id);
                var hidden = Account(4, "20.30", ".Hidden", AccountDomain.Expense, AccountKind.Group, parentId: root.Id);
                var legacy = Account(5, "G1", "Legacy", AccountDomain.Expense, AccountKind.Group);
                var bread = Account(6, "20.10.1", "Bread", AccountDomain.Expense, parentId: food.Id);
                var oldArticle = Account(7, "20.1", "Old", AccountDomain.Expense, parentId: root.Id);
                var currency = Account(8, "2.1", "Dollar", AccountDomain.Currency, currencyCode: "BYN");
                var accounts = new[] { root, food, transport, hidden, legacy, bread, oldArticle, currency };

                using var form = new AddExpenseForm(accounts, new DateTime(2026, 12, 26), _ => null);
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.ShowInTaskbar = false;
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                var groups = ByAccessible<ComboBox>(form, "Вид расхода");
                Assert.Equal(new object[] { "Food", "Transport" }, groups.Items.Cast<object>().ToArray());
                Assert.Equal(food.Id, form.SelectedGroupId);

                var edit = new Transaction
                {
                    Id = 1,
                    Date = new DateTime(2026, 12, 26),
                    DebitAccountId = currency.Id,
                    CreditAccountId = oldArticle.Id,
                    Amount = 5m,
                    Quantity = 1m
                };
                using var editForm = new AddExpenseForm(accounts, edit.Date, _ => null, edit);
                editForm.StartPosition = FormStartPosition.Manual;
                editForm.Location = new Point(-3000, -3000);
                editForm.ShowInTaskbar = false;
                editForm.Show();
                System.Windows.Forms.Application.DoEvents();

                var editGroups = ByAccessible<ComboBox>(editForm, "Вид расхода");
                Assert.Equal(new object[] { "Food", "Transport", "расходы" }, editGroups.Items.Cast<object>().ToArray());
                Assert.Equal(root.Id, editForm.SelectedGroupId);
                Assert.Equal("Old", ByAccessible<ComboBox>(editForm, "Название расхода").Text);
            });
        }

        private static IReadOnlyList<Account> SampleAccounts()
        {
            var group = Account(1, "20.10", "Food", AccountDomain.Expense, AccountKind.Group);
            var article = Account(2, "20.10.1", "Bread", AccountDomain.Expense, parentId: 1);
            var currency = Account(3, "2.1", "Dollar", AccountDomain.Currency, currencyCode: "BYN");
            return new[] { group, article, currency };
        }

        private static T ByAccessible<T>(Control root, string accessibleName) where T : Control
            => Assert.Single(AllControls(root).OfType<T>(), c => c.AccessibleName == accessibleName);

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

        private sealed class CultureScope : IDisposable
        {
            private readonly CultureInfo _ui = CultureInfo.CurrentUICulture;
            private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

            public CultureScope(string culture)
            {
                var info = CultureInfo.GetCultureInfo(culture);
                CultureInfo.CurrentUICulture = info;
                CultureInfo.CurrentCulture = info;
            }

            public void Dispose()
            {
                CultureInfo.CurrentUICulture = _ui;
                CultureInfo.CurrentCulture = _culture;
            }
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
    }
}
