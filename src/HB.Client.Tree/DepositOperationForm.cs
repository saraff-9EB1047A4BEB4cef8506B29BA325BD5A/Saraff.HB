using System.Globalization;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed record DepositDraft(DateTime Date, Account Deposit, OperationKind Kind, decimal Amount, Account Currency)
    {
        public static bool IsDepositOperation(OperationKind kind) =>
            kind is OperationKind.DepositTopUp or OperationKind.DepositWithdrawal or OperationKind.DepositInterest;

        public static string GetLabel(OperationKind kind) => kind switch
        {
            OperationKind.DepositTopUp => HbText.Get(HbKeys.Tree.Operation.DepositTopUp),
            OperationKind.DepositWithdrawal => HbText.Get(HbKeys.Tree.Operation.DepositWithdrawal),
            OperationKind.DepositInterest => HbText.Get(HbKeys.Tree.Operation.DepositInterest),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static (int DepositId, int CurrencyId) GetAccountIds(Transaction tx) =>
            tx.OperationKind == OperationKind.DepositWithdrawal
                ? (tx.DebitAccountId, tx.CreditAccountId)
                : (tx.CreditAccountId, tx.DebitAccountId);

        public Transaction ToTransaction(Transaction? original) => new()
        {
            Id = original?.Id ?? 0,
            Date = Date,
            DebitAccountId = Kind == OperationKind.DepositWithdrawal ? Deposit.Id : Currency.Id,
            CreditAccountId = Kind == OperationKind.DepositWithdrawal ? Currency.Id : Deposit.Id,
            Amount = Amount,
            Quantity = 1m,
            OperationKind = Kind,
            CounterpartyName = Deposit.Name,
            Comment = original?.Comment ?? string.Empty
        };
    }

    internal sealed class DepositOperationForm : Form
    {
        private sealed record AccountChoice(Account Account)
        {
            public override string ToString() => Account.Domain == AccountDomain.Currency
                ? Account.CurrencyCode ?? string.Empty : Account.Name;
        }

        private sealed record KindChoice(OperationKind Kind)
        {
            public override string ToString() => DepositDraft.GetLabel(Kind);
        }

        private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short };
        private readonly ComboBox _deposit = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox _amount = new() { TextAlign = HorizontalAlignment.Right };
        private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList };

        public DepositOperationForm(IReadOnlyList<Account> accounts, DateTime date, Transaction? original,
            Action<DepositDraft> save, Func<string, string?, Account> createAccount)
        {
            Text = HbText.Get(original is null ? HbKeys.Tree.Form.DepositOperationAddTitle : HbKeys.Tree.Form.DepositOperationEditTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(520, 216);

            _date.Value = original?.Date ?? date;
            _amount.Text = original is { } edit ? HbNumber.FormatAmount(edit.Amount) : string.Empty;
            _deposit.AutoCompleteSource = AutoCompleteSource.ListItems;
            _deposit.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            var (depositId, currencyId) = original is null ? ((int?)null, (int?)null) : DepositDraft.GetAccountIds(original);
            LoadChoices(_deposit, accounts.Where(a => a.Domain == AccountDomain.Deposit && a.Kind == AccountKind.Article
                && (a.Id == depositId || !HbComboBoxSearch.IsHiddenValue(a.Name)))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase), depositId);
            LoadChoices(_currency, accounts.Where(a => a.Domain == AccountDomain.Currency && a.Kind == AccountKind.Article
                && !string.IsNullOrWhiteSpace(a.CurrencyCode)
                && (a.Id == currencyId || !(HbComboBoxSearch.IsHiddenValue(a.Name) || HbComboBoxSearch.IsHiddenValue(a.CurrencyCode))))
                .OrderBy(a => a.Code, StringComparer.Ordinal), currencyId);
            _kind.Items.AddRange(new[] { new KindChoice(OperationKind.DepositTopUp), new KindChoice(OperationKind.DepositWithdrawal),
                new KindChoice(OperationKind.DepositInterest) });
            _kind.SelectedItem = new KindChoice(original?.OperationKind ?? OperationKind.DepositTopUp);

            AddRow(HbText.Get(HbKeys.Common.Date), _date, 16);
            AddRow(HbText.Get(HbKeys.Tree.Form.Deposit), _deposit, 48, () => Create(_deposit, false, createAccount));
            AddRow(HbText.Get(HbKeys.Tree.Form.OperationKindLabel), _kind, 80);
            AddRow(HbText.Get(HbKeys.Common.Amount), _amount, 112);
            AddRow(HbText.Get(HbKeys.Olap.Field.Currency), _currency, 144, () => Create(_currency, true, createAccount));

            var saveButton = new Button { Text = HbText.Get(HbKeys.Common.Save), AccessibleName = HbText.Get(HbKeys.Common.Save) };
            var next = new Button { Text = HbText.Get(HbKeys.Common.More), AccessibleName = HbText.Get(HbKeys.Common.More), Visible = original is null };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            next.SetBounds(203, 180, 90, 26);
            saveButton.SetBounds(301, 180, 105, 26);
            cancel.SetBounds(414, 180, 90, 26);
            Controls.AddRange(new Control[] { next, saveButton, cancel });
            AcceptButton = saveButton;
            CancelButton = cancel;

            void UpdateSave() => next.Enabled = saveButton.Enabled = _deposit.SelectedIndex >= 0
                && _kind.SelectedIndex >= 0 && _currency.SelectedIndex >= 0 && TryAmount(out _);

            void Save(bool keepOpen)
            {
                if (_deposit.SelectedItem is not AccountChoice deposit || _kind.SelectedItem is not KindChoice kind
                    || _currency.SelectedItem is not AccountChoice currency || !TryAmount(out var amount))
                {
                    return;
                }

                try
                {
                    save(new DepositDraft(_date.Value.Date, deposit.Account, kind.Kind, amount, currency.Account));
                    if (keepOpen)
                    {
                        _amount.Clear();
                        _deposit.Focus();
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

            _deposit.SelectedIndexChanged += (_, _) => UpdateSave();
            _kind.SelectedIndexChanged += (_, _) => UpdateSave();
            _amount.TextChanged += (_, _) => UpdateSave();
            HbAmountInput.Attach(_amount);
            _currency.SelectedIndexChanged += (_, _) => UpdateSave();
            saveButton.Click += (_, _) => Save(false);
            next.Click += (_, _) => Save(true);
            UpdateSave();
            HbComboBoxSearch.Attach(_deposit);
            HbComboBoxSearch.Attach(_kind);
            HbComboBoxSearch.Attach(_currency);
        }

        private void AddRow(string label, Control field, int top, Action? create = null)
        {
            Controls.Add(new Label { Text = label, Left = 16, Top = top, Width = 128, TextAlign = ContentAlignment.MiddleLeft });
            field.AccessibleName = label;
            field.SetBounds(148, top, 257, 25);
            Controls.Add(field);
            if (create is not null)
            {
                var button = new Button { Text = HbText.Get(HbKeys.Common.Create), AccessibleName = HbText.Format(HbKeys.Tree.Form.CreateAccessible, label) };
                button.SetBounds(413, top - 1, 91, 26);
                button.Click += (_, _) => create();
                Controls.Add(button);
            }
        }

        private static void LoadChoices(ComboBox combo, IEnumerable<Account> accounts, int? selectedId)
        {
            var choices = accounts.Select(a => new AccountChoice(a)).ToArray();
            combo.Items.AddRange(choices);
            combo.SelectedIndex = selectedId is int id ? Array.FindIndex(choices, c => c.Account.Id == id)
                : choices.Length > 0 ? 0 : -1;
        }

        private void Create(ComboBox combo, bool currency, Func<string, string?, Account> createAccount)
        {
            var name = HbTextPromptDialog.Prompt(currency ? HbText.Get(HbKeys.Tree.Prompt.CurrencyName) : HbText.Get(HbKeys.Tree.Prompt.DepositName), this);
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
                if (!currency && HbComboBoxSearch.IsHiddenValue(name))
                {
                    throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.DepositNameStartsWithDot));
                }
                if (currency && (HbComboBoxSearch.IsHiddenValue(name) || HbComboBoxSearch.IsHiddenValue(code)))
                {
                    throw new ArgumentException(HbText.Get(HbKeys.Tree.Error.NameAndCurrencyCodeStartWithDot));
                }

                var account = createAccount(name, code);
                var index = -1;
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    if (combo.Items[i] is AccountChoice choice && choice.Account.Id == account.Id)
                    {
                        index = i;
                        break;
                    }
                }
                combo.SelectedIndex = index >= 0 ? index : combo.Items.Add(new AccountChoice(account));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool TryAmount(out decimal amount) => HbNumber.TryEvaluateAmount(_amount.Text, out amount);
    }
}
