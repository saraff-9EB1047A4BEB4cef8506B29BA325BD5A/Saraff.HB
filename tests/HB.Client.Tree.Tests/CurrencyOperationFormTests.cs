using System.Drawing;
using HB.Client.Tree.ComponentModel;
using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class CurrencyOperationFormTests
    {
        [Fact]
        public void Denomination_UsesFixedPreviousToActivePairAndLocksCombos()
        {
            RunSta(() =>
            {
                var oldBase = Currency(2, "1.1", "Старый рубль", "BYR");
                var previous = Currency(3, "1.2", "Средний рубль", "BYN");
                var active = Currency(4, "1.3", "Новый рубль", "BYN2");
                var usd = Currency(5, "2.1", "Доллар", "USD");
                var baseAccounts = new[] { oldBase, previous, active };
                CurrencyDraft? saved = null;

                using var form = new CurrencyOperationForm(DateTime.Today, baseAccounts, active, new[] { usd }, null,
                    draft => saved = draft, (_, _) => throw new InvalidOperationException());
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.ShowInTaskbar = false;

                var kind = Combo(form, "Тип операции");
                var source = Combo(form, "Отдаю: валюта");
                var destination = Combo(form, "Получаю: валюта");
                var addCurrency = Button(form, "Создать: Получаю");
                var save = Button(form, "Сохранить");

                kind.SelectedIndex = 3;
                Assert.Equal(OperationKind.Denomination, form.SelectedKind);
                Assert.False(source.Enabled);
                Assert.False(destination.Enabled);
                Assert.False(addCurrency.Enabled);
                Assert.Equal(3, source.Items.Count);
                Assert.Equal(3, destination.Items.Count);
                Assert.Equal(previous.Id, form.SelectedSource?.Id);
                Assert.Equal(active.Id, form.SelectedDestination?.Id);

                Amount(form, "Отдаю: сумма").Text = "10000";
                Amount(form, "Получаю: сумма").Text = "1";
                var draft = form.Draft;
                Assert.NotNull(draft);
                Assert.Equal(OperationKind.Denomination, draft.Kind);
                Assert.Equal((previous.Id, 10000m, active.Id, 1m),
                    (draft.Source.Id, draft.SourceAmount, draft.Destination.Id, draft.DestinationAmount));
                Assert.True(save.Enabled);

                form.Show();
                System.Windows.Forms.Application.DoEvents();
                save.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.NotNull(saved);
                Assert.Equal(OperationKind.Denomination, saved.Kind);
                Assert.Equal((previous.Id, 10000m, active.Id, 1m),
                    (saved.Source.Id, saved.SourceAmount, saved.Destination.Id, saved.DestinationAmount));
            });
        }

        [Fact]
        public void Denomination_RejectsSameAccountAndSameCurrencyCode()
        {
            RunSta(() =>
            {
                var only = Currency(2, "1.1", "Старый рубль", "BYR");
                var single = new CurrencyOperationForm(DateTime.Today, new[] { only }, only, Array.Empty<Account>(), null,
                    _ => { }, (_, _) => throw new InvalidOperationException());
                using (single)
                {
                    Combo(single, "Тип операции").SelectedIndex = 3;
                    Amount(single, "Отдаю: сумма").Text = "100";
                    Amount(single, "Получаю: сумма").Text = "1";
                    Assert.Null(single.Draft);
                    Assert.Contains("Нужны два счёта", single.HintText);
                    Assert.False(Button(single, "Сохранить").Enabled);
                }

                var sameCodeOld = Currency(3, "1.1", "Старый рубль", "BYN");
                var sameCodeNew = Currency(4, "1.2", "Новый рубль", "BYN");
                using (var sameCode = new CurrencyOperationForm(DateTime.Today, new[] { sameCodeOld, sameCodeNew }, sameCodeNew,
                    Array.Empty<Account>(), null, _ => { }, (_, _) => throw new InvalidOperationException()))
                {
                    Combo(sameCode, "Тип операции").SelectedIndex = 3;
                    Amount(sameCode, "Отдаю: сумма").Text = "100";
                    Amount(sameCode, "Получаю: сумма").Text = "1";
                    Assert.Null(sameCode.Draft);
                    Assert.Contains("разные коды валют", sameCode.HintText);
                }

                var oldBase = Currency(5, "1.1", "Старый рубль", "BYR");
                var newBase = Currency(6, "1.2", "Новый рубль", "BYN");
                using var sameAccount = new CurrencyOperationForm(DateTime.Today, new[] { oldBase, newBase }, newBase,
                    Array.Empty<Account>(), null, _ => { }, (_, _) => throw new InvalidOperationException());
                var kind = Combo(sameAccount, "Тип операции");
                kind.SelectedIndex = 3;
                Amount(sameAccount, "Отдаю: сумма").Text = "100";
                Amount(sameAccount, "Получаю: сумма").Text = "1";
                Assert.NotNull(sameAccount.Draft);
                var source = Combo(sameAccount, "Отдаю: валюта");
                var destination = Combo(sameAccount, "Получаю: валюта");
                source.SelectedIndex = destination.SelectedIndex;
                Assert.Null(sameAccount.Draft);
                Assert.Contains("два разных счёта", sameAccount.HintText);
            });
        }

        [Fact]
        public void Denomination_EditKeepsOriginalPairLocked()
        {
            RunSta(() =>
            {
                var oldBase = Currency(2, "1.1", "Старый рубль", "BYR");
                var middle = Currency(3, "1.2", "Средний рубль", "BYN");
                var active = Currency(4, "1.3", "Новый рубль", "RUB");
                var original = new CurrencyDraft(new DateTime(2026, 1, 15), OperationKind.Denomination,
                    oldBase, 1000m, middle, 1m);

                using var form = new CurrencyOperationForm(DateTime.Today, new[] { oldBase, middle, active }, active,
                    Array.Empty<Account>(), original, _ => { }, (_, _) => throw new InvalidOperationException());
                var kind = Combo(form, "Тип операции");
                var source = Combo(form, "Отдаю: валюта");
                var destination = Combo(form, "Получаю: валюта");

                Assert.Equal(OperationKind.Denomination, form.SelectedKind);
                Assert.False(source.Enabled);
                Assert.False(destination.Enabled);
                Assert.Equal(oldBase.Id, form.SelectedSource?.Id);
                Assert.Equal(middle.Id, form.SelectedDestination?.Id);
                Assert.NotNull(form.Draft);
                Assert.True(Button(form, "Сохранить").Enabled);
                Assert.Equal("Деноминация", kind.Text);
            });
        }

        [Fact]
        public void PurchaseSaleConversion_KeepExistingAccountSets()
        {
            RunSta(() =>
            {
                var oldBase = Currency(2, "1.1", "Старый рубль", "BYR");
                var currentBase = Currency(3, "1.2", "Текущий рубль", "BYN");
                var usd = Currency(4, "2.1", "Доллар", "USD");
                var eur = Currency(5, "2.2", "Евро", "EUR");
                var foreign = new[] { usd, eur };

                using var form = new CurrencyOperationForm(DateTime.Today, new[] { oldBase, currentBase }, currentBase,
                    foreign, null, _ => { }, (_, _) => throw new InvalidOperationException());
                var kind = Combo(form, "Тип операции");
                var source = Combo(form, "Отдаю: валюта");
                var destination = Combo(form, "Получаю: валюта");
                var addCurrency = Button(form, "Создать: Получаю");

                Assert.Equal(OperationKind.Purchase, form.SelectedKind);
                Assert.False(source.Enabled);
                Assert.True(destination.Enabled);
                Assert.True(addCurrency.Enabled);
                Assert.Equal(currentBase.Id, form.SelectedSource?.Id);
                Assert.Contains(foreign, a => a.Id == form.SelectedDestination?.Id);

                kind.SelectedIndex = 1;
                Assert.Equal(OperationKind.Sale, form.SelectedKind);
                Assert.True(source.Enabled);
                Assert.False(destination.Enabled);
                Assert.Equal(currentBase.Id, form.SelectedDestination?.Id);
                Assert.Contains(foreign, a => a.Id == form.SelectedSource?.Id);

                kind.SelectedIndex = 2;
                Assert.Equal(OperationKind.Conversion, form.SelectedKind);
                Assert.True(source.Enabled);
                Assert.True(destination.Enabled);
                Assert.Contains(foreign, a => a.Id == form.SelectedSource?.Id);
                Assert.Contains(foreign, a => a.Id == form.SelectedDestination?.Id);

                kind.SelectedIndex = 3;
                Assert.Equal(OperationKind.Denomination, form.SelectedKind);
                Assert.False(source.Enabled);
                Assert.False(destination.Enabled);
                Assert.False(addCurrency.Enabled);
                Assert.Equal(oldBase.Id, form.SelectedSource?.Id);
                Assert.Equal(currentBase.Id, form.SelectedDestination?.Id);

                kind.SelectedIndex = 0;
                Assert.False(source.Enabled);
                Assert.True(destination.Enabled);
                Assert.True(addCurrency.Enabled);
                Assert.Equal(currentBase.Id, form.SelectedSource?.Id);
                Assert.Contains(foreign, a => a.Id == form.SelectedDestination?.Id);
            });
        }

        [Fact]
        public void Denomination_GetAccountAmountsAndIcon()
        {
            var transaction = new Transaction { OperationKind = OperationKind.Denomination, Amount = 1000m, Quantity = 1m };
            Assert.Equal((1000m, 1m), transaction.GetAccountAmounts());
            Assert.Equal(HbIcons.CurOpDenomination, HbIcons.For(OperationKind.Denomination));
        }

        [Fact]
        public void HiddenCurrencyName_IsExcludedFromCurrencyChoices()
        {
            RunSta(() =>
            {
                var active = Currency(1, "1.1", "Рубль", "BYN");
                var hidden = Currency(2, "2.6", ".WMZ", "WMZ");
                var eur = Currency(3, "2.1", "Евро", "EUR");
                using var form = new CurrencyOperationForm(DateTime.Today, new[] { active }, active,
                    new[] { hidden, eur }, null, _ => { }, (_, _) => throw new InvalidOperationException());

                var source = Combo(form, "Отдаю: валюта");
                var destination = Combo(form, "Получаю: валюта");
                Assert.Equal(new[] { "BYN" }, source.Items.Cast<object>().Select(i => i.ToString()));
                Assert.Equal(new[] { "EUR" }, destination.Items.Cast<object>().Select(i => i.ToString()));
            });
        }

        [Fact]
        public void CurrencyOperationForm_AcceptsMathematicalExpressionsInBothAmounts()
        {
            RunSta(() =>
            {
                var oldBase = Currency(1, "1.1", "Старый рубль", "BYR");
                var currentBase = Currency(2, "1.2", "Текущий рубль", "BYN");
                var usd = Currency(3, "2.1", "Доллар", "USD");
                CurrencyDraft? saved = null;

                using var form = new CurrencyOperationForm(DateTime.Today, new[] { oldBase, currentBase }, currentBase,
                    new[] { usd }, null, draft => saved = draft, (_, _) => throw new InvalidOperationException());
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.ShowInTaskbar = false;
                form.Show();
                System.Windows.Forms.Application.DoEvents();

                var sourceAmount = Amount(form, "Отдаю: сумма");
                var destinationAmount = Amount(form, "Получаю: сумма");
                var save = Button(form, "Сохранить");

                sourceAmount.Text = "100*2";
                destinationAmount.Text = "10+5-3";
                var draft = form.Draft;
                Assert.NotNull(draft);
                Assert.Equal((200m, 12m), (draft.SourceAmount, draft.DestinationAmount));
                Assert.True(save.Enabled);

                destinationAmount.Text = "1/0";
                Assert.Null(form.Draft);
                Assert.False(save.Enabled);
                Assert.NotEmpty(form.HintText);

                destinationAmount.Text = "(10+5)*2";
                sourceAmount.Text = "100/4";
                Assert.True(save.Enabled);
                sourceAmount.Focus();
                destinationAmount.Focus();
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal(HbNumber.FormatAmount(25m), sourceAmount.Text);

                save.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.NotNull(saved);
                Assert.Equal((25m, 30m), (saved!.SourceAmount, saved.DestinationAmount));
            });
        }

        private static Account Currency(int id, string code, string name, string currencyCode, int? parent = null) => new()
        {
            Id = id,
            Code = code,
            Name = name,
            Kind = AccountKind.Article,
            Domain = AccountDomain.Currency,
            CurrencyCode = currencyCode,
            ParentAccountId = parent
        };

        private static ComboBox Combo(Form form, string accessibleName) =>
            form.Controls.OfType<ComboBox>().Single(c => c.AccessibleName == accessibleName);

        private static TextBox Amount(Form form, string accessibleName) =>
            form.Controls.OfType<TextBox>().Single(c => c.AccessibleName == accessibleName);

        private static Button Button(Form form, string accessibleName) =>
            form.Controls.OfType<Button>().Single(b => b.AccessibleName == accessibleName);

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
