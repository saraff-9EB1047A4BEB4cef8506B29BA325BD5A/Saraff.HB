using HB.Domain;

using HB.Localization;

namespace HB.Client.Tree
{
    public sealed record ExpenseArticleTarget(Account Account, string GroupPath, string Display)
    {
        public override string ToString() => Display;
    }

    public sealed record ExpenseGroupTarget(Account Group, string GroupPath, string Display)
    {
        public override string ToString() => Display;
    }

    public static class ExpensePropertyTargets
    {
        public static string GroupPath(IReadOnlyList<Account> accounts, int? groupId)
        {
            if (groupId is not int id)
            {
                return HbText.Get(HbKeys.Tree.Find.NoGroup);
            }

            var byId = accounts.ToDictionary(a => a.Id);
            if (!byId.ContainsKey(id))
            {
                return HbText.Get(HbKeys.Tree.Find.NoGroup);
            }

            var parts = new List<string>();
            var visited = new HashSet<int>();
            int? currentId = id;
            while (currentId is int current && visited.Add(current) && byId.TryGetValue(current, out var account))
            {
                parts.Add(account.Name);
                currentId = account.ParentAccountId;
            }

            parts.Reverse();
            return string.Join(" / ", parts);
        }

        public static IReadOnlyList<ExpenseArticleTarget> BuildMergeTargets(
            Account source,
            IReadOnlyList<Account> accounts)
        {
            var raw = accounts
                .Where(a => a.Domain == AccountDomain.Expense
                    && a.Kind == AccountKind.Article
                    && a.Id != source.Id
                    && !HbComboBoxSearch.IsHiddenValue(a.Name))
                .Select(a =>
                {
                    var path = GroupPath(accounts, a.ParentAccountId);
                    return new { Account = a, GroupPath = path, Base = a.Name + " — " + path };
                })
                .OrderBy(x => x.GroupPath, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Account.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Account.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var duplicates = raw
                .GroupBy(x => x.Base, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return raw
                .Select(x => new ExpenseArticleTarget(
                    x.Account,
                    x.GroupPath,
                    duplicates.Contains(x.Base) ? x.Base + " (" + x.Account.Code + ")" : x.Base))
                .ToList();
        }

        public static IReadOnlyList<ExpenseGroupTarget> BuildMoveTargets(
            Account article,
            IReadOnlyList<Account> accounts)
        {
            var raw = accounts
                .Where(a => a.Domain == AccountDomain.Expense
                    && a.Kind == AccountKind.Group
                    && a.Id != article.ParentAccountId
                    && !HbComboBoxSearch.IsHiddenValue(a.Name))
                .Select(a => new { Group = a, Path = GroupPath(accounts, a.Id) })
                .OrderBy(x => x.Path, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Group.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Group.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var duplicates = raw
                .GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return raw
                .Select(x => new ExpenseGroupTarget(
                    x.Group,
                    x.Path,
                    duplicates.Contains(x.Path) ? x.Path + " (" + x.Group.Code + ")" : x.Path))
                .ToList();
        }
    }

    public sealed class ExpenseMergeDialog : Form
    {
        private readonly ComboBox _destination = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = HbText.Get(HbKeys.Tree.Form.TargetArticle)
        };
        private readonly Button _ok = new();

        public ExpenseMergeDialog(
            Account source,
            string sourceGroupPath,
            IReadOnlyList<ExpenseArticleTarget> targets)
        {
            Text = HbText.Get(HbKeys.Tree.Form.MergeDialogTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(480, 164);

            var sourceLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.SourceArticle),
                Left = 12,
                Top = 15,
                Width = 100,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var sourceText = new TextBox
            {
                Left = 120,
                Top = 12,
                Width = 348,
                ReadOnly = true,
                Text = source.Name + " — " + sourceGroupPath,
                AccessibleName = HbText.Get(HbKeys.Tree.Form.SourceArticle)
            };

            var destinationLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.TargetArticle),
                Left = 12,
                Top = 47,
                Width = 100,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _destination.SetBounds(120, 44, 348, 25);

            var warning = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.MergeHint),
                Left = 12,
                Top = 78,
                Width = 456,
                Height = 34
            };

            _ok.Text = HbText.Get(HbKeys.Common.OkLatin);
            _ok.AccessibleName = HbText.Get(HbKeys.Common.OkLatin);
            _ok.DialogResult = DialogResult.OK;
            _ok.SetBounds(260, 126, 100, 26);

            var cancel = new Button
            {
                Text = HbText.Get(HbKeys.Common.Cancel),
                AccessibleName = HbText.Get(HbKeys.Common.Cancel),
                DialogResult = DialogResult.Cancel,
                Left = 368,
                Top = 126,
                Width = 100,
                Height = 26
            };

            AcceptButton = _ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { sourceLabel, sourceText, destinationLabel, _destination, warning, _ok, cancel });

            _destination.Items.AddRange(targets.Cast<object>().ToArray());
            HbComboBoxSearch.Attach(_destination);
            _destination.SelectedIndexChanged += (_, _) => UpdateOk();
            ActiveControl = _destination;
            Shown += (_, _) => _destination.Focus();
            UpdateOk();
        }

        public Account? SelectedDestination => (_destination.SelectedItem as ExpenseArticleTarget)?.Account;

        public bool IsValidInput => SelectedDestination is not null;

        private void UpdateOk()
        {
            _ok.Enabled = IsValidInput;
        }
    }

    public sealed class ExpenseMoveDialog : Form
    {
        private readonly ComboBox _group = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = HbText.Get(HbKeys.Tree.Form.TargetGroup)
        };
        private readonly Button _ok = new();

        public ExpenseMoveDialog(
            Account article,
            string currentGroupPath,
            IReadOnlyList<ExpenseGroupTarget> targets)
        {
            Text = HbText.Get(HbKeys.Tree.Form.MoveDialogTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(480, 152);

            var articleLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.Article),
                Left = 12,
                Top = 15,
                Width = 100,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var articleText = new TextBox
            {
                Left = 120,
                Top = 12,
                Width = 348,
                ReadOnly = true,
                Text = article.Name,
                AccessibleName = HbText.Get(HbKeys.Tree.Form.Article)
            };

            var currentLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.CurrentGroup),
                Left = 12,
                Top = 47,
                Width = 100,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var currentText = new TextBox
            {
                Left = 120,
                Top = 44,
                Width = 348,
                ReadOnly = true,
                Text = currentGroupPath,
                AccessibleName = HbText.Get(HbKeys.Tree.Form.CurrentGroup)
            };

            var targetLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.NewGroup),
                Left = 12,
                Top = 79,
                Width = 100,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _group.SetBounds(120, 76, 348, 25);

            _ok.Text = HbText.Get(HbKeys.Common.OkLatin);
            _ok.AccessibleName = HbText.Get(HbKeys.Common.OkLatin);
            _ok.DialogResult = DialogResult.OK;
            _ok.SetBounds(260, 114, 100, 26);

            var cancel = new Button
            {
                Text = HbText.Get(HbKeys.Common.Cancel),
                AccessibleName = HbText.Get(HbKeys.Common.Cancel),
                DialogResult = DialogResult.Cancel,
                Left = 368,
                Top = 114,
                Width = 100,
                Height = 26
            };

            AcceptButton = _ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { articleLabel, articleText, currentLabel, currentText, targetLabel, _group, _ok, cancel });

            _group.Items.AddRange(targets.Cast<object>().ToArray());
            HbComboBoxSearch.Attach(_group);
            _group.SelectedIndexChanged += (_, _) => UpdateOk();
            ActiveControl = _group;
            Shown += (_, _) => _group.Focus();
            UpdateOk();
        }

        public Account? SelectedGroup => (_group.SelectedItem as ExpenseGroupTarget)?.Group;

        public bool IsValidInput => SelectedGroup is not null;

        private void UpdateOk()
        {
            _ok.Enabled = IsValidInput;
        }
    }
}
