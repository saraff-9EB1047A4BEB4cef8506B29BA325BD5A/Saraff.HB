using HB.Localization;

namespace HB.Client.Tree
{
    public sealed class CurrencyPropertyDialog : Form
    {
        private readonly TextBox _name = new();
        private readonly TextBox _code = new();
        private readonly Button _ok = new();

        public CurrencyPropertyDialog(string title, string? name = null, string? code = null)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(384, 122);

            var nameLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.CurrencyName),
                Left = 12,
                Top = 15,
                Width = 90,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _name.SetBounds(108, 12, 264, 25);
            _name.Text = name ?? string.Empty;
            _name.AccessibleName = HbText.Get(HbKeys.Tree.Prompt.CurrencyName);

            var codeLabel = new Label
            {
                Text = HbText.Get(HbKeys.Tree.Form.CurrencyCode),
                Left = 12,
                Top = 47,
                Width = 90,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _code.SetBounds(108, 44, 80, 25);
            _code.MaxLength = 3;
            _code.CharacterCasing = CharacterCasing.Upper;
            _code.Text = (code ?? string.Empty).ToUpperInvariant();
            _code.AccessibleName = HbText.Get(HbKeys.Tree.Form.CurrencyCode);

            _ok.Text = HbText.Get(HbKeys.Common.OkLatin);
            _ok.AccessibleName = HbText.Get(HbKeys.Common.OkLatin);
            _ok.DialogResult = DialogResult.OK;
            _ok.SetBounds(174, 84, 90, 26);

            var cancel = new Button
            {
                Text = HbText.Get(HbKeys.Common.Cancel),
                AccessibleName = HbText.Get(HbKeys.Common.Cancel),
                DialogResult = DialogResult.Cancel,
                Left = 272,
                Top = 84,
                Width = 100
            };

            AcceptButton = _ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { nameLabel, _name, codeLabel, _code, _ok, cancel });

            _name.TextChanged += (_, _) => UpdateOk();
            _code.TextChanged += (_, _) => UpdateOk();
            UpdateOk();
        }

        public string CurrencyName => _name.Text.Trim();

        public string CurrencyCode => _code.Text.Trim().ToUpperInvariant();

        public bool IsValidInput
            => _name.Text.Trim() is { Length: > 0 and <= 256 } name
                && !HbComboBoxSearch.IsHiddenValue(name)
                && CurrencyCode is { Length: 3 } code
                && code.All(char.IsAsciiLetterUpper);

        private void UpdateOk()
        {
            _ok.Enabled = IsValidInput;
        }
    }
}
