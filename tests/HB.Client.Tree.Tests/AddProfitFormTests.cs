using System.Drawing;
using System.Globalization;
using HB.Domain;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AddProfitFormTests
    {
        [Fact]
        public void AddProfitForm_AcceptsMathematicalExpressionsInAmount()
        {
            RunSta(() =>
            {
                using var scope = new CultureScope("ru-RU");
                var accounts = new[]
                {
                    Account(1, "3.1", "Salary", AccountDomain.Profit),
                    Account(2, "1.1", "Cash", AccountDomain.Currency, currencyCode: "BYN")
                };
                ProfitDraft? saved = null;
                using var form = new AddProfitForm(accounts, new DateTime(2026, 12, 26), null,
                    draft => saved = draft, (_, _) => throw new InvalidOperationException());
                Show(form);

                var amount = ByAccessible<TextBox>(form, "Сумма");
                var save = ByAccessible<Button>(form, "Сохранить");
                var more = ByAccessible<Button>(form, "Еще");

                amount.Text = "123*2";
                Assert.True(save.Enabled);
                Assert.True(more.Enabled);
                save.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.NotNull(saved);
                Assert.Equal(246m, saved!.Amount);

                amount.Text = "1/0";
                Assert.False(save.Enabled);
                Assert.False(more.Enabled);

                amount.Text = "12+56-5";
                Assert.True(save.Enabled);
                more.PerformClick();
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal(63m, saved!.Amount);
                Assert.Equal(string.Empty, amount.Text);
                Assert.False(form.IsDisposed);

                using var normalizeForm = new AddProfitForm(accounts, new DateTime(2026, 12, 26), null,
                    _ => { }, (_, _) => throw new InvalidOperationException());
                Show(normalizeForm);
                var normalizeAmount = ByAccessible<TextBox>(normalizeForm, "Сумма");
                var profit = ByAccessible<ComboBox>(normalizeForm, "Название дохода");
                normalizeAmount.Text = "100/4";
                normalizeAmount.Focus();
                profit.Focus();
                System.Windows.Forms.Application.DoEvents();
                Assert.Equal(HbNumber.FormatAmount(25m), normalizeAmount.Text);
            });
        }

        private static void Show(Form form)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-3000, -3000);
            form.ShowInTaskbar = false;
            form.Show();
            System.Windows.Forms.Application.DoEvents();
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

                    using var scope = new CultureScope("ru-RU");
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
