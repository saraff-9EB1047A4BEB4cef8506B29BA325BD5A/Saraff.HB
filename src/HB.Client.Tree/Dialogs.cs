using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    public static class HbTextPromptDialog
    {
        public static string? Prompt(string title, IWin32Window? owner = null, string? initialValue = null)
        {
            using var form = new Form
            {
                Text = title,
                ClientSize = new Size(364, 87),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false
            };
            var text = new TextBox { Left = 12, Top = 14, Width = 340, Text = initialValue ?? string.Empty };
            var ok = new Button { Text = HbText.Get(HbKeys.Common.OkLatin), DialogResult = DialogResult.OK, Left = 150, Top = 50, Width = 90 };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 250, Top = 50, Width = 100 };
            form.Controls.Add(text);
            form.Controls.Add(ok);
            form.Controls.Add(cancel);
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            return form.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(text.Text) ? text.Text.Trim() : null;
        }

        public static string? PromptPassword(string title)
        {
            using var form = new Form
            {
                Text = title,
                ClientSize = new Size(364, 87),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false
            };
            var text = new TextBox { Left = 12, Top = 14, Width = 340, UseSystemPasswordChar = true };
            var ok = new Button { Text = HbText.Get(HbKeys.Common.OkLatin), DialogResult = DialogResult.OK, Left = 150, Top = 50, Width = 90 };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 250, Top = 50, Width = 100 };
            form.Controls.Add(text);
            form.Controls.Add(ok);
            form.Controls.Add(cancel);
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            return form.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(text.Text) ? text.Text : null;
        }
    }

    public sealed class HbExpenseFindDialog : Form
    {
        private sealed record Entry(Account Article, string GroupName)
        {
            public string Display => Article.Name + " — " + GroupName;

            public override string ToString() => Display;
        }

        private readonly List<Entry> _entries = new();
        private readonly TextBox _filter = new();
        private readonly TextBox _type = new();
        private readonly ComboBox _article = new();
        private readonly Button _ok = new();
        private bool _suppressFilterSync;

        public HbExpenseFindDialog(IReadOnlyList<Account> accounts)
        {
            var groups = accounts
                .Where(a => ExpenseAccountCodes.IsKindGroup(a) && !HbComboBoxSearch.IsHiddenValue(a.Name))
                .ToDictionary(a => a.Id, a => a.Name);
            var articles = accounts
                .Where(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article
                    && a.ParentAccountId is int groupId && groups.ContainsKey(groupId)
                    && !HbComboBoxSearch.IsHiddenValue(a.Name))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            _entries.AddRange(articles.Select(a => new Entry(a, groups[a.ParentAccountId!.Value])));

            BuildLayout();
            PopulateArticles(_entries);
            HbComboBoxSearch.Attach(_article);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ActiveControl = _article;
            _article.Focus();
        }

        public Account? SelectedArticle => (_article.SelectedItem as Entry)?.Article;

        private void BuildLayout()
        {
            Text = HbText.Get(HbKeys.Tree.Find.Title);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(356, 160);

            var filterText = HbText.Get(HbKeys.Tree.Find.Filter);
            var filterLabel = new Label { Text = filterText, Left = 16, Top = 20, Width = 90, TextAlign = ContentAlignment.MiddleLeft };
            _filter.Location = new Point(110, 17);
            _filter.Width = 230;
            _filter.ReadOnly = true;
            _filter.TabStop = false;
            _filter.AccessibleName = filterText;

            var typeText = HbText.Get(HbKeys.Olap.Field.ExpenseCategory);
            var typeLabel = new Label { Text = typeText, Left = 8, Top = 52, Width = 100, TextAlign = ContentAlignment.MiddleLeft };
            _type.Location = new Point(110, 49);
            _type.Width = 230;
            _type.ReadOnly = true;
            _type.TabStop = false;
            _type.AccessibleName = typeText;

            var articleText = HbText.Get(HbKeys.Tree.Find.Article);
            var articleLabel = new Label { Text = articleText, Left = 16, Top = 84, Width = 90, TextAlign = ContentAlignment.MiddleLeft };
            _article.DropDownStyle = ComboBoxStyle.DropDown;
            _article.Location = new Point(110, 81);
            _article.Width = 230;
            _article.AccessibleName = articleText;

            _ok.Text = HbText.Get(HbKeys.Common.Ok);
            _ok.DialogResult = DialogResult.OK;
            _ok.Left = 150;
            _ok.Top = 120;
            _ok.Width = 80;
            _ok.Enabled = false;

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 240, Top = 120, Width = 100 };

            _article.TextChanged += (_, _) =>
            {
                if (!_suppressFilterSync)
                {
                    _filter.Text = _article.Text;
                }
            };
            _article.SelectedIndexChanged += (_, _) =>
            {
                var entry = _article.SelectedItem as Entry;
                _ok.Enabled = entry is not null;
                _type.Text = entry?.GroupName ?? string.Empty;
            };

            AcceptButton = _ok;
            CancelButton = cancel;

            Controls.Add(filterLabel);
            Controls.Add(_filter);
            Controls.Add(typeLabel);
            Controls.Add(_type);
            Controls.Add(articleLabel);
            Controls.Add(_article);
            Controls.Add(_ok);
            Controls.Add(cancel);
        }

        private void PopulateArticles(IReadOnlyList<Entry> items)
        {
            _suppressFilterSync = true;
            try
            {
                _article.BeginUpdate();
                try
                {
                    _article.Items.Clear();
                    _article.Items.AddRange(items.Cast<object>().ToArray());
                }
                finally
                {
                    _article.EndUpdate();
                }

                _article.SelectedIndex = -1;
                _article.Text = string.Empty;
                _filter.Text = string.Empty;
                _ok.Enabled = false;
                _type.Text = string.Empty;
            }
            finally
            {
                _suppressFilterSync = false;
            }
        }
    }
}
