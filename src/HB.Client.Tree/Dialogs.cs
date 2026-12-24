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

        public HbExpenseFindDialog(IReadOnlyList<Account> accounts)
        {
            var articles = accounts
                .Where(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Article
                    && !HbComboBoxSearch.IsHiddenValue(a.Name))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var groups = accounts
                .Where(a => a.Domain == AccountDomain.Expense && a.Kind == AccountKind.Group)
                .ToDictionary(a => a.Id, a => a.Name);

            _entries.AddRange(articles.Select(a => new Entry(a, groups.GetValueOrDefault(a.ParentAccountId ?? 0, HbText.Get(HbKeys.Tree.Find.NoGroup)))));

            BuildLayout();
            ApplyFilter(string.Empty);
            HbComboBoxSearch.Attach(_article);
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

            var filterLabel = new Label { Text = HbText.Get(HbKeys.Tree.Find.Filter), Left = 16, Top = 20, Width = 90, TextAlign = ContentAlignment.MiddleLeft };
            _filter.Location = new Point(110, 17);
            _filter.Width = 230;

            var typeLabel = new Label { Text = HbText.Get(HbKeys.Olap.Field.ExpenseCategory), Left = 8, Top = 52, Width = 100, TextAlign = ContentAlignment.MiddleLeft };
            _type.Location = new Point(110, 49);
            _type.Width = 230;
            _type.ReadOnly = true;

            var articleLabel = new Label { Text = HbText.Get(HbKeys.Tree.Find.Article), Left = 16, Top = 84, Width = 90, TextAlign = ContentAlignment.MiddleLeft };
            _article.DropDownStyle = ComboBoxStyle.DropDownList;
            _article.Location = new Point(110, 81);
            _article.Width = 230;
            _article.DisplayMember = nameof(Entry.Display);

            _ok.Text = HbText.Get(HbKeys.Common.Ok);
            _ok.DialogResult = DialogResult.OK;
            _ok.Left = 150;
            _ok.Top = 120;
            _ok.Width = 80;
            _ok.Enabled = false;

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 240, Top = 120, Width = 100 };

            _filter.TextChanged += (_, _) => ApplyFilter(_filter.Text);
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

        private void ApplyFilter(string filter)
        {
            var term = filter.Trim();
            var items = string.IsNullOrEmpty(term)
                ? _entries
                : _entries.Where(e => e.Display.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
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
        }
    }
}
