using HB.Client.Tree.ComponentModel;
using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    public sealed record ExpenseDraft(
        DateTime Date,
        int GroupId,
        string ArticleName,
        decimal Amount,
        int CurrencyAccountId);

    public sealed class AddExpenseForm : Form
    {
        private readonly IReadOnlyList<Account> _accounts;
        private readonly List<Account> _groups;
        private readonly List<Account> _articles;
        private readonly List<Account> _currencyAccounts;
        private readonly Func<ExpenseDraft, string?> _save;
        private readonly Func<string, Account>? _createGroup;
        private readonly Func<Account, string, Account>? _createArticle;
        private readonly Func<string, string?, Account>? _createCurrency;
        private readonly bool _editMode;

        private readonly DateTimePicker _date = new();
        private readonly ComboBox _group = new();
        private readonly ComboBox _article = new();
        private readonly Button _find = new();
        private readonly TextBox _amount = new() { TextAlign = HorizontalAlignment.Right };
        private readonly ComboBox _currency = new();
        private readonly Button _ok = new();
        private readonly Button _more = new();

        public AddExpenseForm(IReadOnlyList<Account> accounts, DateTime presetDate, Func<ExpenseDraft, string?> save,
            Transaction? edit = null, Func<string, Account>? createGroup = null,
            Func<Account, string, Account>? createArticle = null, Func<string, string?, Account>? createCurrency = null)
        {
            _save = save;
            _accounts = accounts;
            _createGroup = createGroup;
            _createArticle = createArticle;
            _createCurrency = createCurrency;
            _editMode = edit is not null;

            var editArticle = edit is null ? null : accounts.FirstOrDefault(a => a.Id == edit.CreditAccountId);
            int? editGroupId = editArticle?.ParentAccountId;
            int? editCurrencyId = edit?.DebitAccountId;

            _groups = accounts
                .Where(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Group
                    && (a.Id == editGroupId
                        || (ExpenseAccountCodes.IsKindCode(a.Code) && !HbComboBoxSearch.IsHiddenValue(a.Name))))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _articles = accounts
                .Where(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article
                    && (a.Id == editArticle?.Id || !HbComboBoxSearch.IsHiddenValue(a.Name)))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _currencyAccounts = accounts
                .Where(a => a.Domain == AccountDomain.Currency && !string.IsNullOrEmpty(a.CurrencyCode)
                    && (a.Id == editCurrencyId || !(HbComboBoxSearch.IsHiddenValue(a.Name) || HbComboBoxSearch.IsHiddenValue(a.CurrencyCode))))
                .ToList();

            BuildLayout(presetDate, _editMode);

            if (edit is not null)
            {
                PresetForEdit(edit);
            }
            else if (_group.Items.Count > 0)
            {
                _group.SelectedIndex = 0;
            }

            UpdateButtons();
            HbComboBoxSearch.Attach(_group);
            HbComboBoxSearch.Attach(_article, allowFreeText: true);
            HbComboBoxSearch.Attach(_currency);
        }

        private ExpenseDraft Draft => new(SelectedDate, SelectedGroupId, ArticleName, Amount, SelectedCurrencyAccountId);

        public DateTime SelectedDate => _date.Value.Date;

        public int SelectedGroupId => _group.SelectedIndex >= 0 && _group.SelectedIndex < _groups.Count
            ? _groups[_group.SelectedIndex].Id
            : 0;

        public string ArticleName => _article.Text.Trim();

        public decimal Amount => HbNumber.TryEvaluateAmount(_amount.Text, out var amount) ? amount : 0m;

        public int SelectedCurrencyAccountId => _currency.SelectedIndex >= 0 ? _currencyAccounts[_currency.SelectedIndex].Id : 0;

        private void BuildLayout(DateTime presetDate, bool editMode)
        {
            Text = HbText.Get(editMode ? HbKeys.Tree.Form.ExpenseEditTitle : HbKeys.Tree.Form.ExpenseAddTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(520, 225);
            KeyPreview = true;

            var dateLabel = new Label { Text = HbText.Get(HbKeys.Common.Date), Left = 16, Top = 20, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _date.Format = DateTimePickerFormat.Short;
            _date.Location = new Point(130, 17);
            _date.Width = 276;
            _date.Value = presetDate;

            var groupLabel = new Label { Text = HbText.Get(HbKeys.Olap.Field.ExpenseCategory), Left = 16, Top = 52, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _group.DropDownStyle = ComboBoxStyle.DropDownList;
            _group.AccessibleName = HbText.Get(HbKeys.Olap.Field.ExpenseCategory);
            _group.Location = new Point(130, 49);
            _group.Width = 276;
            foreach (var group in _groups)
            {
                _group.Items.Add(group.Name);
            }

            var groupCreate = new Button
            {
                Text = HbText.Get(HbKeys.Common.Create),
                AccessibleName = HbText.Get(HbKeys.Tree.Form.CreateCategoryAccessible),
                Left = 414,
                Top = 48,
                Width = 90,
                Height = 26
            };

            var articleLabel = new Label { Text = HbText.Get(HbKeys.Tree.Form.ExpenseName), Left = 16, Top = 84, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _article.DropDownStyle = ComboBoxStyle.DropDown;
            _article.AccessibleName = HbText.Get(HbKeys.Tree.Form.ExpenseName);
            _article.Location = new Point(130, 81);
            _article.Width = 194;
            _article.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            _article.AutoCompleteSource = AutoCompleteSource.ListItems;

            _find.Text = HbText.Get(HbKeys.Tree.Form.Find);
            _find.SetBounds(330, 80, 78, 26);

            var articleCreate = new Button
            {
                Text = HbText.Get(HbKeys.Common.Create),
                AccessibleName = HbText.Get(HbKeys.Tree.Form.CreateExpenseNameAccessible),
                Left = 414,
                Top = 80,
                Width = 90,
                Height = 26
            };

            var menuIconSize = SystemInformation.SmallIconSize.Width;
            var articleMenu = new ContextMenuStrip
            {
                ImageScalingSize = new Size(menuIconSize, menuIconSize)
            };
            var searchItem = new ToolStripMenuItem(HbText.Get(HbKeys.Tree.Form.FindCategoryByName))
            {
                Image = HbImageProvider.GetMenuIcon(HbIcons.Search, menuIconSize)
            };
            searchItem.Click += (_, _) => OpenSearch();
            articleMenu.Items.Add(searchItem);
            _article.ContextMenuStrip = articleMenu;

            var amountLabel = new Label { Text = HbText.Get(HbKeys.Tree.Form.Amount), Left = 16, Top = 116, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _amount.AccessibleName = HbText.Get(HbKeys.Tree.Form.Amount);
            _amount.Location = new Point(130, 113);
            _amount.Width = 276;

            var currencyLabel = new Label { Text = HbText.Get(HbKeys.Olap.Field.Currency), Left = 16, Top = 148, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _currency.DropDownStyle = ComboBoxStyle.DropDownList;
            _currency.AccessibleName = HbText.Get(HbKeys.Olap.Field.Currency);
            _currency.Location = new Point(130, 145);
            _currency.Width = 276;
            foreach (var account in _currencyAccounts)
            {
                _currency.Items.Add(account.CurrencyCode ?? string.Empty);
            }
            if (_currency.Items.Count > 0)
            {
                _currency.SelectedIndex = 0;
            }

            var currencyCreate = new Button
            {
                Text = HbText.Get(HbKeys.Common.Create),
                AccessibleName = HbText.Get(HbKeys.Tree.Form.CreateCurrencyAccessible),
                Left = 414,
                Top = 144,
                Width = 90,
                Height = 26
            };

            _ok.Text = HbText.Get(HbKeys.Common.Save);
            _ok.AccessibleName = HbText.Get(HbKeys.Common.Save);
            _ok.DialogResult = DialogResult.OK;
            _ok.SetBounds(301, 185, 105, 26);

            _more.Text = HbText.Get(HbKeys.Common.More);
            _more.AccessibleName = HbText.Get(HbKeys.Common.More);
            _more.SetBounds(203, 185, 90, 26);
            _more.Visible = !editMode;

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 414, Top = 185, Width = 90, Height = 26 };

            _ok.Click += OnOk;
            _more.Click += OnMore;
            _find.Click += (_, _) => OpenSearch();
            groupCreate.Click += (_, _) => CreateGroup();
            articleCreate.Click += (_, _) => CreateArticle();
            currencyCreate.Click += (_, _) => CreateCurrency();
            _group.SelectedIndexChanged += (_, _) => { ReloadArticles(); UpdateButtons(); };
            _article.TextChanged += (_, _) => UpdateButtons();
            _amount.TextChanged += (_, _) => UpdateButtons();
            _amount.Leave += (_, _) => NormalizeAmount();
            _currency.SelectedIndexChanged += (_, _) => UpdateButtons();
            KeyDown += (_, e) =>
            {
                if (e.Control && e.KeyCode == Keys.F)
                {
                    e.SuppressKeyPress = true;
                    OpenSearch();
                }
            };

            AcceptButton = _ok;
            CancelButton = cancel;

            Controls.Add(dateLabel);
            Controls.Add(_date);
            Controls.Add(groupLabel);
            Controls.Add(_group);
            Controls.Add(groupCreate);
            Controls.Add(articleLabel);
            Controls.Add(_article);
            Controls.Add(_find);
            Controls.Add(articleCreate);
            Controls.Add(amountLabel);
            Controls.Add(_amount);
            Controls.Add(currencyLabel);
            Controls.Add(_currency);
            Controls.Add(currencyCreate);
            Controls.Add(_ok);
            Controls.Add(_more);
            Controls.Add(cancel);
        }

        private void CreateGroup()
        {
            if (_createGroup is null)
            {
                return;
            }

            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.ExpenseGroupName), this);
            if (name is null)
            {
                return;
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.Error.NameStartsWithDot), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var group = _createGroup(name);
                var index = _groups.FindIndex(g => g.Id == group.Id);
                if (index < 0)
                {
                    _groups.Add(group);
                    _group.Items.Add(group.Name);
                    index = _groups.Count - 1;
                }
                _group.SelectedIndex = index;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CreateArticle()
        {
            if (_createArticle is null || _group.SelectedIndex < 0 || _group.SelectedIndex >= _groups.Count)
            {
                return;
            }

            var initial = _article.Text.Trim();
            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.ExpenseName), this, initial.Length > 0 ? initial : null);
            if (name is null)
            {
                return;
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.Error.NameStartsWithDot), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var article = _createArticle(_groups[_group.SelectedIndex], name);
                if (_articles.All(a => a.Id != article.Id))
                {
                    _articles.Add(article);
                }
                if (!_article.Items.Contains(article.Name))
                {
                    _article.Items.Add(article.Name);
                }
                _article.Text = article.Name;
                _article.SelectionStart = _article.Text.Length;
                UpdateButtons();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CreateCurrency()
        {
            if (_createCurrency is null)
            {
                return;
            }

            var name = HbTextPromptDialog.Prompt(HbText.Get(HbKeys.Tree.Prompt.CurrencyName), this);
            if (name is null)
            {
                return;
            }
            if (HbComboBoxSearch.IsHiddenValue(name))
            {
                MessageBox.Show(this, HbText.Get(HbKeys.Tree.Error.NameStartsWithDot), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var code = HbTextPromptDialog.Prompt(HbText.Format(HbKeys.Tree.Prompt.CurrencyCode, "BYN"), this)?.ToUpperInvariant();
            if (code is null)
            {
                return;
            }

            try
            {
                var account = _createCurrency(name, code);
                var index = _currencyAccounts.FindIndex(a => a.Id == account.Id);
                if (index < 0)
                {
                    _currencyAccounts.Add(account);
                    _currency.Items.Add(account.CurrencyCode ?? string.Empty);
                    index = _currencyAccounts.Count - 1;
                }
                _currency.SelectedIndex = index;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PresetForEdit(Transaction edit)
        {
            _date.Value = edit.Date;

            var article = _accounts.FirstOrDefault(a => a.Id == edit.CreditAccountId);
            if (article is not null)
            {
                var groupIndex = _groups.FindIndex(g => g.Id == article.ParentAccountId);
                if (groupIndex >= 0)
                {
                    _group.SelectedIndex = groupIndex;
                }

                _article.Text = article.Name;
            }

            _amount.Text = HbNumber.FormatAmount(edit.Amount);

            for (int i = 0; i < _currencyAccounts.Count; i++)
            {
                if (_currencyAccounts[i].Id == edit.DebitAccountId)
                {
                    _currency.SelectedIndex = i;
                    break;
                }
            }
        }

        private void ReloadArticles()
        {
            var groupId = SelectedGroupId;
            _article.Items.Clear();
            var names = _articles
                .Where(a => a.ParentAccountId == groupId)
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(a => a.Name)
                .ToArray();
            _article.Items.AddRange(names);
            _article.Text = string.Empty;
        }

        private void OpenSearch()
        {
            using var dialog = new HbExpenseFindDialog(_accounts);
            if (dialog.ShowDialog() != DialogResult.OK || dialog.SelectedArticle is not Account article)
            {
                return;
            }

            if (article.ParentAccountId is int groupId)
            {
                var index = _groups.FindIndex(g => g.Id == groupId);
                if (index >= 0)
                {
                    _group.SelectedIndex = index;
                }
            }

            _article.Text = article.Name;
            _article.SelectionStart = _article.Text.Length;
            UpdateButtons();
        }

        private void NormalizeAmount()
        {
            if (HbNumber.TryParseAmount(_amount.Text, out _))
            {
                return;
            }

            if (!HbNumber.TryEvaluateAmount(_amount.Text, out var amount))
            {
                return;
            }

            _amount.Text = HbNumber.FormatAmount(amount);
            _amount.SelectionStart = _amount.Text.Length;
        }

        private void UpdateButtons()
        {
            var valid = _group.SelectedIndex >= 0
                && !string.IsNullOrWhiteSpace(_article.Text)
                && HbNumber.TryEvaluateAmount(_amount.Text, out _)
                && _currency.SelectedIndex >= 0;
            _ok.Enabled = valid;
            _more.Enabled = valid;
        }

        private bool TrySave(out string? error)
        {
            error = null;
            try
            {
                error = _save(Draft);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            return error is null;
        }

        private void OnOk(object? sender, EventArgs e)
        {
            if (!TrySave(out var error))
            {
                MessageBox.Show(this, error, HbText.Get(HbKeys.Tree.Form.ExpenseAddTitle), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
            }
        }

        private void OnMore(object? sender, EventArgs e)
        {
            if (!TrySave(out var error))
            {
                MessageBox.Show(this, error, HbText.Get(HbKeys.Tree.Form.ExpenseAddTitle), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var name = _article.Text.Trim();
            if (!_article.Items.Contains(name))
            {
                _article.Items.Add(name);
            }

            _amount.Clear();
            _article.Focus();
            _article.SelectAll();
        }
    }
}
