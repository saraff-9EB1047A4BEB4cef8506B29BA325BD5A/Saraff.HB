using System.Globalization;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed record CurrencyDraft(DateTime Date, OperationKind Kind, Account Source, decimal SourceAmount,
        Account Destination, decimal DestinationAmount);

    internal sealed class CurrencyOperationForm : Form
    {
        private sealed record Choice(Account Account)
        {
            public override string ToString() => Account.CurrencyCode ?? string.Empty;
        }

        private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Short };
        private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = HbText.Get(HbKeys.Tree.Form.OperationType) };
        private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = HbText.Get(HbKeys.Tree.Form.GiveCurrencyAccessible) };
        private readonly ComboBox _destination = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = HbText.Get(HbKeys.Tree.Form.ReceiveCurrencyAccessible) };
        private readonly TextBox _sourceAmount = new() { TextAlign = HorizontalAlignment.Right, AccessibleName = HbText.Get(HbKeys.Tree.Form.GiveAmountAccessible) };
        private readonly TextBox _destinationAmount = new() { TextAlign = HorizontalAlignment.Right, AccessibleName = HbText.Get(HbKeys.Tree.Form.ReceiveAmountAccessible) };
        private readonly Label _hint = new();
        private readonly Button _createSource = new() { Text = HbText.Get(HbKeys.Common.Create), AccessibleName = HbText.Get(HbKeys.Tree.Form.CreateGiveAccessible) };
        private readonly Button _createDestination = new() { Text = HbText.Get(HbKeys.Common.Create), AccessibleName = HbText.Get(HbKeys.Tree.Form.CreateReceiveAccessible) };
        private readonly Button _more = new() { Text = HbText.Get(HbKeys.Common.More), AccessibleName = HbText.Get(HbKeys.Common.More) };
        private readonly Button _save = new() { Text = HbText.Get(HbKeys.Common.Save), AccessibleName = HbText.Get(HbKeys.Common.Save) };
        private readonly List<Account> _baseAccounts;
        private readonly List<Account> _foreign;
        private readonly Account? _baseAccount;
        private readonly CurrencyDraft? _original;
        private readonly OperationKind[] _kinds;

        public CurrencyOperationForm(DateTime date, IReadOnlyList<Account> baseAccounts, Account? baseAccount,
            IEnumerable<Account> foreign, CurrencyDraft? original, Action<CurrencyDraft> save, Func<string, string, Account> createCurrency)
        {
            Text = HbText.Get(original is null ? HbKeys.Tree.Form.CurrencyOperationAddTitle : HbKeys.Tree.Form.CurrencyOperationEditTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(600, 234);

            _baseAccount = baseAccount;
            _baseAccounts = baseAccounts.ToList();
            _original = original;
            _foreign = foreign.OrderBy(a => a.CurrencyCode, StringComparer.OrdinalIgnoreCase).ToList();
            _date.Value = original?.Date ?? date;
            _sourceAmount.Text = original is { } edit ? HbNumber.FormatAmount(edit.SourceAmount) : string.Empty;
            _destinationAmount.Text = original is { } editAmount ? HbNumber.FormatAmount(editAmount.DestinationAmount) : string.Empty;
            _kinds = new[] { OperationKind.Purchase, OperationKind.Sale, OperationKind.Conversion, OperationKind.Denomination };
            _kind.Items.AddRange(new object[] { HbText.Get(HbKeys.Tree.Node.Purchase), HbText.Get(HbKeys.Tree.Node.Sale), HbText.Get(HbKeys.Tree.Node.Conversion), HbText.Get(HbKeys.Tree.Node.Denomination) });
            _kind.SelectedIndex = original is null ? 0 : Math.Max(0, Array.IndexOf(_kinds, original.Kind));
            LoadCurrencies(original?.Source.Id, original?.Destination.Id);

            Place(new Label { Text = HbText.Get(HbKeys.Common.Date) }, 16, 16, 264);
            Place(_date, 16, 40, 264);
            Place(new Label { Text = HbText.Get(HbKeys.Tree.Form.OperationType) }, 320, 16, 264);
            Place(_kind, 320, 40, 264);
            Place(new Label { Text = HbText.Get(HbKeys.Tree.Form.Give) }, 16, 79, 264);
            Place(new Label { Text = HbText.Get(HbKeys.Tree.Form.Receive) }, 320, 79, 264);
            Place(new Label { Text = "→", TextAlign = ContentAlignment.MiddleCenter }, 280, 103, 40);
            Place(_source, 16, 103, 180);
            Place(_createSource, 200, 102, 80, 26);
            Place(_destination, 320, 103, 180);
            Place(_createDestination, 504, 102, 80, 26);
            Place(_sourceAmount, 16, 134, 264);
            Place(_destinationAmount, 320, 134, 264);
            Place(_hint, 16, 166, 568);

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            _more.Visible = original is null;
            Place(_more, 283, 194, 90, 26);
            Place(_save, 381, 194, 105, 26);
            Place(cancel, 494, 194, 90, 26);
            AcceptButton = _save;
            CancelButton = cancel;

            void Save(bool keepOpen)
            {
                if (ValidateInput() is not { } draft)
                {
                    return;
                }

                try
                {
                    save(draft);
                    if (keepOpen)
                    {
                        _sourceAmount.Clear();
                        _destinationAmount.Clear();
                        _sourceAmount.Focus();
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
                if (_kind.SelectedIndex >= 0)
                {
                    LoadCurrencies();
                }
                else
                {
                    ValidateInput();
                }
            };
            _source.SelectedIndexChanged += (_, _) => ValidateInput();
            _destination.SelectedIndexChanged += (_, _) => ValidateInput();
            _sourceAmount.TextChanged += (_, _) => ValidateInput();
            _destinationAmount.TextChanged += (_, _) => ValidateInput();
            HbAmountInput.Attach(_sourceAmount);
            HbAmountInput.Attach(_destinationAmount);
            _createSource.Click += (_, _) => CreateCurrency(createCurrency, true);
            _createDestination.Click += (_, _) => CreateCurrency(createCurrency, false);
            _save.Click += (_, _) => Save(false);
            _more.Click += (_, _) => Save(true);
            HbComboBoxSearch.Attach(_kind);
            HbComboBoxSearch.Attach(_source);
            HbComboBoxSearch.Attach(_destination);
        }

        private OperationKind Kind => _kind.SelectedIndex >= 0 && _kind.SelectedIndex < _kinds.Length
            ? _kinds[_kind.SelectedIndex]
            : OperationKind.Purchase;

        internal OperationKind SelectedKind => Kind;

        internal Account? SelectedSource => (_source.SelectedItem as Choice)?.Account;

        internal Account? SelectedDestination => (_destination.SelectedItem as Choice)?.Account;

        internal string HintText => _hint.Text;

        internal CurrencyDraft? Draft => ValidateInput();

        private void Place(Control control, int left, int top, int width, int height = 24)
        {
            control.SetBounds(left, top, width, height);
            Controls.Add(control);
        }

        private void LoadCurrencies(int? sourceId = null, int? destinationId = null)
        {
            var kind = Kind;

            if (kind == OperationKind.Denomination)
            {
                var accounts = DenominationAccounts();
                var originalDenomination = _original?.Kind == OperationKind.Denomination;
                var defaultSourceIndex = _baseAccounts.Count >= 2 ? _baseAccounts.Count - 2 : _baseAccounts.Count - 1;
                var defaultDestinationIndex = _baseAccounts.Count - 1;
                int? selectedSource = originalDenomination
                    ? _original!.Source.Id
                    : _baseAccounts.Count >= 2 ? _baseAccounts[^2].Id : _baseAccounts.Count == 1 ? _baseAccounts[0].Id : null;
                int? selectedDestination = originalDenomination
                    ? _original!.Destination.Id
                    : _baseAccounts.Count > 0 ? _baseAccounts[^1].Id : null;
                Load(_source, accounts, false, selectedSource, defaultSourceIndex);
                Load(_destination, accounts, false, selectedDestination, defaultDestinationIndex);
                SyncCreateButtons();
                ValidateInput();
                return;
            }

            sourceId ??= (_source.SelectedItem as Choice)?.Account.Id;
            destinationId ??= (_destination.SelectedItem as Choice)?.Account.Id;
            var foreignSourceId = _foreign.Any(a => a.Id == sourceId) ? sourceId : null;
            var foreignDestinationId = _foreign.Any(a => a.Id == destinationId) ? destinationId : null;
            var sourceFixedBase = kind == OperationKind.Purchase;
            var destinationFixedBase = kind == OperationKind.Sale;
            IEnumerable<Account> FixedBase() => _baseAccount is null ? Array.Empty<Account>() : new[] { _baseAccount };
            Load(_source, sourceFixedBase ? FixedBase() : _foreign, !sourceFixedBase,
                sourceFixedBase ? sourceId : foreignSourceId ?? foreignDestinationId);
            Load(_destination, destinationFixedBase ? FixedBase() : _foreign, !destinationFixedBase,
                destinationFixedBase ? destinationId : foreignDestinationId ?? foreignSourceId);
            SyncCreateButtons();
            ValidateInput();

            void Load(ComboBox combo, IEnumerable<Account> accounts, bool enabled, int? selectedId, int? defaultIndex = null)
            {
                var choices = accounts
                    .Where(a => !(HbComboBoxSearch.IsHiddenValue(a.Name) || HbComboBoxSearch.IsHiddenValue(a.CurrencyCode))
                        || (selectedId.HasValue && a.Id == selectedId.Value))
                    .Select(a => new Choice(a))
                    .ToArray();
                combo.Items.Clear();
                combo.Items.AddRange(choices);
                var selected = selectedId.HasValue ? Array.FindIndex(choices, c => c.Account.Id == selectedId.Value) : -1;
                if (selected < 0)
                {
                    selected = choices.Length == 0 ? -1 : Math.Clamp(defaultIndex ?? 0, 0, choices.Length - 1);
                }
                combo.Enabled = enabled;
                combo.SelectedIndex = selected;
            }
        }

        private List<Account> DenominationAccounts()
        {
            var accounts = _baseAccounts.ToList();
            if (_original?.Kind == OperationKind.Denomination)
            {
                if (accounts.All(a => a.Id != _original.Source.Id))
                {
                    accounts.Add(_original.Source);
                }
                if (accounts.All(a => a.Id != _original.Destination.Id))
                {
                    accounts.Add(_original.Destination);
                }
            }
            return accounts;
        }

        private void SyncCreateButtons()
        {
            _createSource.Enabled = _source.Enabled;
            _createDestination.Enabled = _destination.Enabled;
        }

        private void CreateCurrency(Func<string, string, Account> createCurrency, bool forSource)
        {
            if (HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.CurrencyName), this) is not { } name
                || HbTextPromptDialog.Prompt(HbText.Format(HbKeys.Tree.Prompt.CurrencyCode, "USD"), this)?.ToUpperInvariant() is not { } code)
            {
                return;
            }
            if (HbComboBoxSearch.IsHiddenValue(name) || HbComboBoxSearch.IsHiddenValue(code))
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.Error.NameAndCodeStartWithDot), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var account = createCurrency(name, code);
                if (_foreign.All(a => a.Id != account.Id))
                {
                    _foreign.Add(account);
                }
                if (forSource)
                {
                    LoadCurrencies(sourceId: account.Id);
                }
                else
                {
                    LoadCurrencies(destinationId: account.Id);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private CurrencyDraft? ValidateInput()
        {
            CurrencyDraft? draft = null;
            if (_kind.SelectedIndex < 0)
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintType);
            }
            else if (Kind is OperationKind.Purchase or OperationKind.Sale && _baseAccount is null)
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintNoBase);
            }
            else if (Kind == OperationKind.Denomination && _original?.Kind != OperationKind.Denomination && _baseAccounts.Count < 2)
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintTwoBaseAccounts);
            }
            else if (_source.SelectedItem is not Choice source || _destination.SelectedItem is not Choice destination)
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintSelectCurrencies);
            }
            else if (Kind == OperationKind.Denomination && source.Account.Id == destination.Account.Id)
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintTwoDifferentBaseAccounts);
            }
            else if (string.Equals(source.Account.CurrencyCode, destination.Account.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                _hint.Text = Kind == OperationKind.Denomination
                    ? HbText.Get(HbKeys.Tree.Form.CurrencyHintBaseCodesDiffer)
                    : HbText.Get(HbKeys.Tree.Form.CurrencyHintChooseTwoCurrencies);
            }
            else if (!TryAmount(_sourceAmount.Text, out var from) || !TryAmount(_destinationAmount.Text, out var to))
            {
                _hint.Text = HbText.Get(HbKeys.Tree.Form.CurrencyHintTwoPositiveAmounts);
            }
            else
            {
                _hint.Text = string.Empty;
                draft = new CurrencyDraft(_date.Value.Date, Kind, source.Account, from, destination.Account, to);
            }
            _save.Enabled = draft is not null;
            _more.Enabled = draft is not null && _more.Visible;
            return draft;
        }

        private static bool TryAmount(string text, out decimal amount) => HbNumber.TryEvaluateAmount(text, out amount);
    }
}
