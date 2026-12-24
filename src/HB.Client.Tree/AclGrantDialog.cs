using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed class AclGrantDialog : Form
    {
        internal sealed record SubjectOption(int Id, string Name, bool IsGroup)
        {
            public string Display => IsGroup
                ? HbText.Format(HbKeys.Tree.Admin.GroupOption, Name)
                : HbText.Format(HbKeys.Tree.Admin.UserOption, Name);

            public override string ToString() => Display;
        }

        internal sealed record TablespaceOption(int Id, string Name)
        {
            public override string ToString() => Name;
        }

        private readonly ComboBox _subject = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = HbText.Get(HbKeys.Tree.Admin.Subject)
        };

        private readonly ComboBox _tablespace = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = HbText.Get(HbKeys.Tree.Admin.Tablespace)
        };

        private readonly Button _ok = new() { Text = HbText.Get(HbKeys.Common.OkLatin), AccessibleName = HbText.Get(HbKeys.Common.OkLatin), DialogResult = DialogResult.OK };

        public AclGrantDialog(IReadOnlyList<SubjectOption> subjects, IReadOnlyList<TablespaceOption> tablespaces)
        {
            Text = HbText.Get(HbKeys.Tree.Command.GrantAccessButton);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(460, 140);

            _subject.Items.AddRange(subjects
                .Where(s => !HbComboBoxSearch.IsHiddenValue(s.Display))
                .Cast<object>()
                .ToArray());
            _tablespace.Items.AddRange(tablespaces
                .Where(t => !HbComboBoxSearch.IsHiddenValue(t.Name))
                .Cast<object>()
                .ToArray());

            Controls.Add(new Label { Text = HbText.Get(HbKeys.Tree.Admin.Subject), Left = 16, Top = 16, Width = 130, TextAlign = ContentAlignment.MiddleLeft });
            _subject.SetBounds(154, 13, 290, 25);
            Controls.Add(_subject);
            Controls.Add(new Label { Text = HbText.Get(HbKeys.Tree.Admin.Tablespace), Left = 16, Top = 50, Width = 130, TextAlign = ContentAlignment.MiddleLeft });
            _tablespace.SetBounds(154, 47, 290, 25);
            Controls.Add(_tablespace);

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            _ok.SetBounds(262, 100, 85, 26);
            cancel.SetBounds(355, 100, 89, 26);
            Controls.AddRange(new Control[] { _ok, cancel });
            AcceptButton = _ok;
            CancelButton = cancel;

            _subject.SelectedIndexChanged += (_, _) => UpdateOk();
            _tablespace.SelectedIndexChanged += (_, _) => UpdateOk();
            UpdateOk();
            HbComboBoxSearch.Attach(_subject);
            HbComboBoxSearch.Attach(_tablespace);
        }

        public SubjectOption? SelectedSubject => _subject.SelectedItem as SubjectOption;

        public TablespaceOption? SelectedTablespace => _tablespace.SelectedItem as TablespaceOption;

        public int? SelectedSubjectId => SelectedSubject?.Id;

        public int? SelectedTablespaceId => SelectedTablespace?.Id;

        private void UpdateOk() => _ok.Enabled = SelectedSubject is not null && SelectedTablespace is not null;
    }
}
