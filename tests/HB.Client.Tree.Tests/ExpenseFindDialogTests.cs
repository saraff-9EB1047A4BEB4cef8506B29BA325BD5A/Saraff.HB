using System.Drawing;
using System.Globalization;
using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class ExpenseFindDialogTests
    {
        [Fact]
        public void FindDialog_FilterIsReadOnlyAndFocusStartsInArticle()
        {
            RunSta(() =>
            {
                using var scope = new CultureScope("ru-RU");
                using var dialog = new HbExpenseFindDialog(SampleAccounts());
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-3000, -3000);
                dialog.ShowInTaskbar = false;
                dialog.Show();
                System.Windows.Forms.Application.DoEvents();

                var filter = ByAccessible<TextBox>(dialog, "Фильтр");
                var type = ByAccessible<TextBox>(dialog, "Вид расхода");
                var article = ByAccessible<ComboBox>(dialog, "Наименование");
                var ok = dialog.Controls.OfType<Button>().Single(b => b.DialogResult == DialogResult.OK);

                Assert.True(filter.ReadOnly);
                Assert.False(filter.TabStop);
                Assert.Same(article, dialog.ActiveControl);
                Assert.False(ok.Enabled);

                article.Text = "Bre";
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal("Bre", article.Text);
                Assert.Equal("Bre", filter.Text);
                Assert.Single(article.Items);
                var selected = dialog.SelectedArticle;
                Assert.NotNull(selected);
                Assert.Equal("Bread", selected!.Name);
                Assert.Equal("Food", type.Text);
                Assert.True(ok.Enabled);

                article.Text = "zzz";
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal("zzz", filter.Text);
                Assert.Empty(article.Items);
                Assert.Null(dialog.SelectedArticle);
                Assert.Equal(string.Empty, type.Text);
                Assert.False(ok.Enabled);

                article.Text = "";
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal(3, article.Items.Count);
                Assert.Equal(string.Empty, filter.Text);
                Assert.False(ok.Enabled);
            });
        }

        private static Account Account(int id, string code, string name, AccountDomain domain,
            AccountKind kind = AccountKind.Article, int? parentId = null) => new()
        {
            Id = id,
            Code = code,
            Name = name,
            Domain = domain,
            Kind = kind,
            ParentAccountId = parentId
        };

        private static IReadOnlyList<Account> SampleAccounts()
        {
            var root = Account(6, "20", "расходы", AccountDomain.Expense, AccountKind.Group);
            var food = Account(1, "20.10", "Food", AccountDomain.Expense, AccountKind.Group, root.Id);
            var drink = Account(4, "20.20", "Drink", AccountDomain.Expense, AccountKind.Group, root.Id);
            var bread = Account(2, "20.10.1", "Bread", AccountDomain.Expense, parentId: food.Id);
            var milk = Account(3, "20.10.2", "Milk", AccountDomain.Expense, parentId: food.Id);
            var juice = Account(5, "20.20.1", "Juice", AccountDomain.Expense, parentId: drink.Id);
            var legacyArticle = Account(7, "20.1", "Legacy", AccountDomain.Expense, parentId: root.Id);
            var legacyGroup = Account(8, "G1", "Legacy group", AccountDomain.Expense, AccountKind.Group);
            var legacyItem = Account(9, "G1.1", "Legacy item", AccountDomain.Expense, parentId: legacyGroup.Id);
            return new[] { root, food, drink, bread, milk, juice, legacyArticle, legacyGroup, legacyItem };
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
