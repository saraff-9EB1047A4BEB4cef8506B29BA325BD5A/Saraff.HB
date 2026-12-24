using HB.Localization;

namespace HB.Client.Tree
{
    internal sealed class MembershipDialog : Form
    {
        internal sealed record Option(int Id, string Display)
        {
            public override string ToString() => Display;
        }

        private readonly ComboBox _value = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = HbText.Get(HbKeys.Tree.Form.ChoiceAccessible)
        };

        private readonly Button _ok = new() { Text = HbText.Get(HbKeys.Common.OkLatin), AccessibleName = HbText.Get(HbKeys.Common.OkLatin), DialogResult = DialogResult.OK };

        public MembershipDialog(string title, string label, IReadOnlyList<Option> options)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(420, 110);

            _value.Items.AddRange(options
                .Where(o => !HbComboBoxSearch.IsHiddenValue(o.Display))
                .Cast<object>()
                .ToArray());

            Controls.Add(new Label { Text = label, Left = 16, Top = 16, Width = 120, TextAlign = ContentAlignment.MiddleLeft });
            _value.SetBounds(142, 13, 262, 25);
            Controls.Add(_value);

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel };
            _ok.SetBounds(222, 70, 85, 26);
            cancel.SetBounds(315, 70, 89, 26);
            Controls.AddRange(new Control[] { _ok, cancel });
            AcceptButton = _ok;
            CancelButton = cancel;

            _value.SelectedIndexChanged += (_, _) => UpdateOk();
            UpdateOk();
            HbComboBoxSearch.Attach(_value);
        }

        public Option? Selected => _value.SelectedItem as Option;

        public int? SelectedId => Selected?.Id;

        private void UpdateOk() => _ok.Enabled = Selected is not null;
    }
}
