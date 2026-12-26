using System.Globalization;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed record ProfitDraft(DateTime Date, int ProfitAccountId, decimal Amount, int CurrencyAccountId);

    internal sealed class AddProfitForm : Form
    {
        private sealed record Choice(int Id, string Label)
        {
            public override string ToString() => Label;
        }

        private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short };
        private readonly ComboBox _profit = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox _amount = new() { TextAlign = HorizontalAlignment.Right };
        private readonly ComboBox _currency = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Button _save = new() { Text = HbText.Get(HbKeys.Common.Save), AccessibleName = HbText.Get(HbKeys.Common.Save) };
        private readonly Button _more = new() { Text = HbText.Get(HbKeys.Common.More), AccessibleName = HbText.Get(HbKeys.Common.More) };

        public AddProfitForm(IReadOnlyList<Account> accounts, DateTime date, Transaction? original,
            Action<ProfitDraft> save, Func<string, string?, Account> createAccount)
        {
            Text = HbText.Get(original is null ? HbKeys.Tree.Form.ProfitAddTitle : HbKeys.Tree.Form.ProfitEditTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(480, 184);

            _date.Value = original?.Date ?? date;
            _amount.Text = original is { } edit ? HbNumber.FormatAmount(edit.Amount) : string.Empty;
            _profit.AutoCompleteSource = AutoCompleteSource.ListItems;
            _profit.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            var profitId = original?.DebitAccountId;
            var currencyId = original?.CreditAccountId;
            LoadChoices(_profit, accounts.Where(a => a.Domain == AccountDomain.Profit && a.Kind == AccountKind.Article
                && (a.Id == profitId || !HbComboBoxSearch.IsHiddenValue(a.Name)))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase), profitId);
            LoadChoices(_currency, accounts.Where(a => a.Domain == AccountDomain.Currency && !string.IsNullOrWhiteSpace(a.CurrencyCode)
                && (a.Id == currencyId || !(HbComboBoxSearch.IsHiddenValue(a.Name) || HbComboBoxSearch.IsHiddenValue(a.CurrencyCode))))
                .OrderBy(a => a.Code, StringComparer.Ordinal), currencyId);

            AddRow(HbText.Get(HbKeys.Common.Date), _date, 16);
            AddRow(HbText.Get(HbKeys.Tree.Form.IncomeName), _profit, 48, () => Create(_profit, false, createAccount));
            AddRow(HbText.Get(HbKeys.Common.Amount), _amount, 80);
            AddRow(HbText.Get(HbKeys.Olap.Field.Currency), _currency, 112, () => Create(_currency, true, createAccount));

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            _more.Visible = original is null;
            _more.SetBounds(163, 148, 90, 26);
            _save.SetBounds(261, 148, 105, 26);
            cancel.SetBounds(374, 148, 90, 26);
            Controls.AddRange(new Control[] { _more, _save, cancel });
            AcceptButton = _save;
            CancelButton = cancel;

            void Save(bool keepOpen)
            {
                if (_profit.SelectedItem is not Choice profit || _currency.SelectedItem is not Choice currency || !TryAmount(out var amount))
                {
                    return;
                }

                try
                {
                    save(new ProfitDraft(_date.Value.Date, profit.Id, amount, currency.Id));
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

            _profit.SelectedIndexChanged += (_, _) => UpdateSave();
            _amount.TextChanged += (_, _) => UpdateSave();
            HbAmountInput.Attach(_amount);
            _currency.SelectedIndexChanged += (_, _) => UpdateSave();
            _save.Click += (_, _) => Save(false);
            _more.Click += (_, _) => Save(true);
            UpdateSave();
            HbComboBoxSearch.Attach(_profit);
            HbComboBoxSearch.Attach(_currency);
        }

        private void AddRow(string label, Control field, int top, Action? create = null)
        {
            Controls.Add(new Label { Text = label, Left = 16, Top = top, Width = 128, TextAlign = ContentAlignment.MiddleLeft });
            field.AccessibleName = label;
            field.SetBounds(148, top, 215, 25);
            Controls.Add(field);
            if (create is not null)
            {
                var button = new Button { Text = HbText.Get(HbKeys.Common.Create), AccessibleName = HbText.Format(HbKeys.Tree.Form.CreateAccessible, label) };
                button.SetBounds(371, top - 1, 93, 26);
                button.Click += (_, _) => create();
                Controls.Add(button);
            }
        }

        private static Choice ToChoice(Account account) => new(account.Id,
            account.Domain == AccountDomain.Currency ? account.CurrencyCode ?? string.Empty : account.Name);

        private static void LoadChoices(ComboBox combo, IEnumerable<Account> accounts, int? selectedId)
        {
            var choices = accounts.Select(ToChoice).ToArray();
            combo.Items.AddRange(choices);
            combo.SelectedIndex = selectedId is int id
                ? Array.FindIndex(choices, c => c.Id == id)
                : choices.Length > 0 ? 0 : -1;
        }

        private void Create(ComboBox combo, bool currency, Func<string, string?, Account> createAccount)
        {
            var name = HbTextPromptDialog.Prompt(currency ? HbText.Get(HbKeys.Tree.Prompt.CurrencyName) : HbText.Get(HbKeys.Tree.Prompt.IncomeName), this);
            if (name is null)
            {
                return;
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.Error.NameStartsWithDot), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string? code = null;
            if (currency)
            {
                code = HbTextPromptDialog.Prompt(HbText.Format(HbKeys.Tree.Prompt.CurrencyCode, "BYN"), this)?.ToUpperInvariant();
                if (code is null)
                {
                    return;
                }
            }

            try
            {
                var choice = ToChoice(createAccount(name, code));
                var index = combo.Items.IndexOf(choice);
                combo.SelectedIndex = index >= 0 ? index : combo.Items.Add(choice);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool TryAmount(out decimal amount) => HbNumber.TryEvaluateAmount(_amount.Text, out amount);

        private void UpdateSave()
        {
            var valid = _profit.SelectedIndex >= 0 && _currency.SelectedIndex >= 0 && TryAmount(out _);
            _save.Enabled = valid;
            _more.Enabled = valid && _more.Visible;
        }
    }
}
