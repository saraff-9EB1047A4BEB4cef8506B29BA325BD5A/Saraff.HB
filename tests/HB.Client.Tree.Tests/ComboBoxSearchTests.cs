using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class ComboBoxSearchTests
    {
        [Fact]
        public void Attach_CompletesByContainsCaseInsensitive()
        {
            RunSta(() =>
            {
                using var form = new Form();
                var combo = new ComboBox();
                combo.Items.AddRange(new object[] { "Продукты", "Макароны", "Картофель" });
                form.Controls.Add(combo);
                HbComboBoxSearch.Attach(combo);

                combo.Text = "к";
                Assert.Equal("к", combo.Text);
                Assert.Equal("Картофель", combo.GetItemText(combo.SelectedItem));
                Assert.Equal(3, combo.Items.Count);

                combo.Text = "карт";
                Assert.Equal("карт", combo.Text);
                Assert.Equal("Картофель", combo.GetItemText(combo.SelectedItem));
                Assert.Single(combo.Items);

                combo.Text = "рон";
                Assert.Equal("рон", combo.Text);
                Assert.Equal("Макароны", combo.GetItemText(combo.SelectedItem));
                Assert.Single(combo.Items);

                combo.Text = "";
                Assert.Equal(3, combo.Items.Count);
            });
        }

        [Fact]
        public void OperationForms_HideDotValuesAndEnableSearchEverywhere()
        {
            RunSta(() =>
            {
                var group = Account(1, "20", "Продукты", AccountDomain.Expense, AccountKind.Group);
                var hiddenGroup = Account(2, "21", ".Скрытая", AccountDomain.Expense, AccountKind.Group);
                var article = Account(3, "20.1", "Хлеб", AccountDomain.Expense, AccountKind.Article, group.Id);
                var hiddenArticle = Account(4, "21.1", ".Скрытый", AccountDomain.Expense, AccountKind.Article, hiddenGroup.Id);
                var currency = Account(5, "1.2", "Рубль", AccountDomain.Currency, AccountKind.Article, null, "BYN");
                var hiddenCurrency = Account(6, "1.3", "Скрытая", AccountDomain.Currency, AccountKind.Article, null, ".BAD");
                var profit = Account(7, "10", "Зарплата", AccountDomain.Profit, AccountKind.Article);
                var hiddenProfit = Account(8, "11", ".Скрытый доход", AccountDomain.Profit, AccountKind.Article);
                var deposit = Account(9, "3.1", "Вклад", AccountDomain.Deposit, AccountKind.Article);
                var hiddenDeposit = Account(10, "3.2", ".Скрытый вклад", AccountDomain.Deposit, AccountKind.Article);
                var counterparty = Account(11, "6.1", "Должник", AccountDomain.Liability, AccountKind.Article);
                var hiddenCounterparty = Account(12, "6.2", ".Скрытый контрагент", AccountDomain.Liability, AccountKind.Article);
                var accounts = new[]
                {
                    group, hiddenGroup, article, hiddenArticle, currency, hiddenCurrency, profit, hiddenProfit,
                    deposit, hiddenDeposit, counterparty, hiddenCounterparty
                };

                var forms = new Form[]
                {
                    new AddExpenseForm(accounts, DateTime.Today, _ => null),
                    new AddProfitForm(accounts, DateTime.Today, null, _ => { }, (_, _) => throw new InvalidOperationException()),
                    new CurrencyOperationForm(DateTime.Today, new[] { currency }, currency,
                        new[] { currency, hiddenCurrency }, null, _ => { }, (_, _) => throw new InvalidOperationException()),
                    new DepositOperationForm(accounts, DateTime.Today, null, _ => { }, (_, _) => throw new InvalidOperationException()),
                    new LiabilityOperationForm(accounts, DateTime.Today, null, _ => { }, (_, _, _) => throw new InvalidOperationException())
                };

                try
                {
                    foreach (var form in forms)
                    {
                        var combos = form.Controls.OfType<ComboBox>().ToArray();
                        Assert.NotEmpty(combos);
                        foreach (var combo in combos)
                        {
                            Assert.Equal(ComboBoxStyle.DropDown, combo.DropDownStyle);
                            Assert.Equal(AutoCompleteMode.SuggestAppend, combo.AutoCompleteMode);
                            Assert.NotEqual(AutoCompleteSource.None, combo.AutoCompleteSource);
                            foreach (var item in combo.Items)
                            {
                                Assert.False(HbComboBoxSearch.IsHiddenValue(combo.GetItemText(item)));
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

        private static Account Account(int id, string code, string name, AccountDomain domain, AccountKind kind,
            int? parent = null, string? currencyCode = null) => new()
        {
            Id = id,
            Code = code,
            Name = name,
            Domain = domain,
            Kind = kind,
            ParentAccountId = parent,
            CurrencyCode = currencyCode
        };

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
