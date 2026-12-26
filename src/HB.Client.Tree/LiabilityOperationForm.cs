using System.Globalization;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed record LiabilityDraft(DateTime Date, OperationKind Kind, Account Counterparty, decimal Amount, Account Currency)
    {
        public static bool IsLiabilityOperation(OperationKind kind) =>
            kind is OperationKind.Receivable or OperationKind.ReceivableRepayment or OperationKind.Payable or OperationKind.PayableRepayment;

        public static string GetGroupCode(OperationKind kind) => kind switch
        {
            OperationKind.Receivable or OperationKind.ReceivableRepayment => "6",
            OperationKind.Payable or OperationKind.PayableRepayment => "7",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string GetLabel(OperationKind kind) => kind switch
        {
            OperationKind.Receivable => HbText.Get(HbKeys.Tree.Operation.Receivable),
            OperationKind.ReceivableRepayment => HbText.Get(HbKeys.Tree.Operation.ReceivableRepayment),
            OperationKind.Payable => HbText.Get(HbKeys.Tree.Operation.Payable),
            OperationKind.PayableRepayment => HbText.Get(HbKeys.Tree.Operation.PayableRepayment),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static bool IsCounterparty(Account account, OperationKind kind) =>
            account.Domain == AccountDomain.Liability && account.Kind == AccountKind.Article
            && account.Code.StartsWith(GetGroupCode(kind) + ".", StringComparison.Ordinal);

        private static bool IsCurrencyDebit(OperationKind kind) => kind is OperationKind.Receivable or OperationKind.PayableRepayment;

        public static (int CounterpartyId, int CurrencyId) GetAccountIds(Transaction tx) => IsCurrencyDebit(tx.OperationKind)
            ? (tx.CreditAccountId, tx.DebitAccountId) : (tx.DebitAccountId, tx.CreditAccountId);

        public Transaction ToTransaction(Transaction? original) => new()
        {
            Id = original?.Id ?? 0,
            Date = Date,
            DebitAccountId = IsCurrencyDebit(Kind) ? Currency.Id : Counterparty.Id,
            CreditAccountId = IsCurrencyDebit(Kind) ? Counterparty.Id : Currency.Id,
            Amount = Amount,
            Quantity = original?.Quantity ?? 1m,
            OperationKind = Kind,
            CounterpartyName = Counterparty.Name,
            Comment = original?.Comment ?? string.Empty
        };
    }

    internal sealed class LiabilityOperationForm : Form
    {
        private sealed record AccountChoice(Account Account)
        {
            public override string ToString() => Account.Domain == AccountDomain.Currency
                ? Account.CurrencyCode ?? string.Empty : Account.Name;
        }

        private sealed record KindChoice(OperationKind Kind)
        {
            public override string ToString() => LiabilityDraft.GetLabel(Kind);
        }

        private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short };
        private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _counterparty = new() { DropDownStyle = ComboBoxStyle.DropDownList, AutoCompleteSource = AutoCompleteSource.ListItems, AutoCompleteMode = AutoCompleteMode.SuggestAppend };
        private readonly TextBox _amount = new() { TextAlign = HorizontalAlignment.Right };
        private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList };

        public LiabilityOperationForm(IReadOnlyList<Account> accounts, DateTime date, Transaction? original,
            Action<LiabilityDraft> save, Func<string, string?, OperationKind, Account> createAccount)
        {
            Text = HbText.Get(original is null ? HbKeys.Tree.Form.LiabilityOperationAddTitle : HbKeys.Tree.Form.LiabilityOperationEditTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;

            var available = accounts.ToList();
            var (counterpartyId, currencyId) = original is null ? ((int?)null, (int?)null) : LiabilityDraft.GetAccountIds(original);
            _date.Value = original?.Date ?? date;
            _amount.Text = original is { } edit ? HbNumber.FormatAmount(edit.Amount) : string.Empty;
            _kind.Items.AddRange(new[] { new KindChoice(OperationKind.Receivable), new KindChoice(OperationKind.ReceivableRepayment),
                new KindChoice(OperationKind.Payable), new KindChoice(OperationKind.PayableRepayment) });
            _kind.SelectedItem = new KindChoice(original?.OperationKind ?? OperationKind.Receivable);
            _kind.Enabled = original is null;

            void LoadCounterparties(int? id, string? name = null)
            {
                var kind = ((KindChoice)_kind.SelectedItem!).Kind;
                var choices = available.Where(a => LiabilityDraft.IsCounterparty(a, kind)
                    && (a.Id == id || !HbComboBoxSearch.IsHiddenValue(a.Name)))
                    .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                if (id.HasValue && !choices.Any(a => a.Id == id) && !string.IsNullOrEmpty(name))
                {
                    id = choices.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))?.Id ?? id;
                }
                LoadChoices(_counterparty, choices, id);
            }

            void LoadCurrencies(int? id) => LoadChoices(_currency, available
                .Where(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article && !string.IsNullOrWhiteSpace(a.CurrencyCode)
                    && (a.Id == id || !(HbComboBoxSearch.IsHiddenValue(a.Name) || HbComboBoxSearch.IsHiddenValue(a.CurrencyCode))))
                .OrderBy(a => a.Code, StringComparer.Ordinal), id);

            LoadCounterparties(counterpartyId, original?.CounterpartyName);
            LoadCurrencies(currencyId);
            bool needsAccounts = original is not null && (_counterparty.SelectedIndex < 0 || _currency.SelectedIndex < 0);
            ClientSize = new Size(552, needsAccounts ? 257 : 216);

            void Create(bool currency)
            {
                var originalName = _counterparty.SelectedIndex < 0 ? original?.CounterpartyName : null;
                var name = HbTextPromptDialog.Prompt(currency ? HbText.Get(HbKeys.Tree.Prompt.CurrencyName) : HbText.Get(HbKeys.Tree.Prompt.CounterpartyName), this,
                    currency ? null : originalName);
                if (name is null)
                {
                    return;
                }

                var code = currency ? HbTextPromptDialog.Prompt(HbText.Format(HbKeys.Tree.Prompt.CurrencyCode, "BYN"), this)?.ToUpperInvariant() : null;
                if (currency && code is null)
                {
                    return;
                }

                try
                {
                    if (HbComboBoxSearch.IsHiddenValue(name) || (currency && HbComboBoxSearch.IsHiddenValue(code)))
                    {
                        throw new ArgumentException(currency
                            ? HbText.Get(HbKeys.Tree.Error.NameAndCurrencyCodeStartWithDot)
                            : HbText.Get(HbKeys.Tree.Error.CounterpartyNameStartsWithDot));
                    }

                    var account = createAccount(name, code, ((KindChoice)_kind.SelectedItem!).Kind);
                    if (!available.Any(a => a.Id == account.Id))
                    {
                        available.Add(account);
                    }
                    if (currency)
                    {
                        LoadCurrencies(account.Id);
                    }
                    else
                    {
                        LoadCounterparties(account.Id);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            AddRow(HbText.Get(HbKeys.Common.Date), _date, 16);
            AddRow(HbText.Get(HbKeys.Tree.Form.Operation), _kind, 48);
            AddRow(HbText.Get(HbKeys.Tree.Node.Counterparty), _counterparty, 80, () => Create(false));
            AddRow(HbText.Get(HbKeys.Common.Amount), _amount, 112);
            AddRow(HbText.Get(HbKeys.Olap.Field.Currency), _currency, 144, () => Create(true));

            if (needsAccounts)
            {
                Controls.Add(new Label { Text = HbText.Get(HbKeys.Tree.Form.LiabilityMissingAccountsHint),
                    Left = 16, Top = 176, Width = 520, Height = 38 });
            }

            var saveButton = new Button { Text = HbText.Get(HbKeys.Common.Save), AccessibleName = HbText.Get(HbKeys.Common.Save) };
            var next = new Button { Text = HbText.Get(HbKeys.Common.More), AccessibleName = HbText.Get(HbKeys.Common.More), Visible = original is null };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            int buttonTop = ClientSize.Height - 36;
            next.SetBounds(235, buttonTop, 90, 26);
            saveButton.SetBounds(333, buttonTop, 105, 26);
            cancel.SetBounds(446, buttonTop, 90, 26);
            Controls.AddRange(new Control[] { next, saveButton, cancel });
            AcceptButton = saveButton;
            CancelButton = cancel;

            void UpdateSave() => next.Enabled = saveButton.Enabled = _kind.SelectedIndex >= 0
                && _counterparty.SelectedIndex >= 0 && _currency.SelectedIndex >= 0 && TryAmount(out _);

            void Save(bool keepOpen)
            {
                if (_kind.SelectedItem is not KindChoice kind || _counterparty.SelectedItem is not AccountChoice counterparty
                    || _currency.SelectedItem is not AccountChoice currency || !TryAmount(out var amount))
                {
                    return;
                }

                try
                {
                    save(new LiabilityDraft(_date.Value.Date, kind.Kind, counterparty.Account, amount, currency.Account));
                    if (keepOpen)
                    {
                        _amount.Clear();
                        _amount.Focus();
                    }
                    else
                    {
                        DialogResult = DialogResult.OK;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            _kind.SelectedIndexChanged += (_, _) =>
            {
                if (_kind.SelectedItem is KindChoice kind)
                {
                    var selected = (_counterparty.SelectedItem as AccountChoice)?.Account;
                    LoadCounterparties(selected is not null && LiabilityDraft.IsCounterparty(selected, kind.Kind) ? selected.Id : null);
                }
                UpdateSave();
            };
            _counterparty.SelectedIndexChanged += (_, _) => UpdateSave();
            _currency.SelectedIndexChanged += (_, _) => UpdateSave();
            _amount.TextChanged += (_, _) => UpdateSave();
            HbAmountInput.Attach(_amount);
            next.Click += (_, _) => Save(true);
            saveButton.Click += (_, _) => Save(false);
            UpdateSave();
            HbComboBoxSearch.Attach(_kind);
            HbComboBoxSearch.Attach(_counterparty);
            HbComboBoxSearch.Attach(_currency);
        }

        private void AddRow(string label, Control field, int top, Action? create = null)
        {
            Controls.Add(new Label { Text = label, Left = 16, Top = top, Width = 116, TextAlign = ContentAlignment.MiddleLeft });
            field.AccessibleName = label;
            field.SetBounds(135, top, create is null && field == _kind ? 401 : 302, 25);
            Controls.Add(field);
            if (create is not null)
            {
                var button = new Button { Text = HbText.Get(HbKeys.Common.Create), AccessibleName = HbText.Format(HbKeys.Tree.Form.CreateAccessible, label) };
                button.SetBounds(445, top - 1, 91, 26);
                button.Click += (_, _) => create();
                Controls.Add(button);
            }
        }

        private static void LoadChoices(ComboBox combo, IEnumerable<Account> accounts, int? selectedId)
        {
            var choices = accounts.Select(a => new AccountChoice(a)).ToArray();
            combo.Items.Clear();
            combo.Items.AddRange(choices);
            combo.SelectedIndex = selectedId is int id ? Array.FindIndex(choices, c => c.Account.Id == id) : choices.Length > 0 ? 0 : -1;
        }

        private bool TryAmount(out decimal amount) => HbNumber.TryEvaluateAmount(_amount.Text, out amount);
    }
}
