using HB.Localization;

namespace HB.Client.Tree
{
    public sealed class ChangePasswordDialog : Form
    {
        private readonly TextBox _currentPassword = new();
        private readonly TextBox _newPassword = new();
        private readonly TextBox _confirmPassword = new();
        private readonly Button _ok = new();

        public ChangePasswordDialog()
        {
            BuildLayout();
            UpdateOkState();
        }

        public string CurrentPassword => _currentPassword.Text;

        public string NewPassword => _newPassword.Text;

        public static string? Validate(string? currentPassword, string? newPassword, string? confirmPassword)
        {
            if (string.IsNullOrEmpty(currentPassword))
            {
                return HbText.Get(HbKeys.Tree.ChangePassword.CurrentRequired);
            }

            if (string.IsNullOrEmpty(newPassword))
            {
                return HbText.Get(HbKeys.Tree.ChangePassword.NewRequired);
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                return HbText.Get(HbKeys.Tree.ChangePassword.Mismatch);
            }

            return null;
        }

        private void BuildLayout()
        {
            Text = HbText.Get(HbKeys.Tree.ChangePassword.Title);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(400, 160);

            var currentLabel = new Label { Text = HbText.Get(HbKeys.Tree.ChangePassword.Current), Left = 16, Top = 20, Width = 170, TextAlign = ContentAlignment.MiddleLeft };
            ConfigurePasswordBox(_currentPassword, HbText.Get(HbKeys.Tree.ChangePassword.Current), new Point(194, 17));

            var newLabel = new Label { Text = HbText.Get(HbKeys.Tree.ChangePassword.New), Left = 16, Top = 52, Width = 170, TextAlign = ContentAlignment.MiddleLeft };
            ConfigurePasswordBox(_newPassword, HbText.Get(HbKeys.Tree.ChangePassword.New), new Point(194, 49));

            var confirmLabel = new Label { Text = HbText.Get(HbKeys.Tree.ChangePassword.Confirm), Left = 16, Top = 84, Width = 170, TextAlign = ContentAlignment.MiddleLeft };
            ConfigurePasswordBox(_confirmPassword, HbText.Get(HbKeys.Tree.ChangePassword.Confirm), new Point(194, 81));

            _ok.Text = HbText.Get(HbKeys.Common.Ok);
            _ok.Left = 200;
            _ok.Top = 122;
            _ok.Width = 80;
            _ok.Click += OnOk;

            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 288, Top = 122, Width = 96 };

            AcceptButton = _ok;
            CancelButton = cancel;

            Controls.Add(currentLabel);
            Controls.Add(_currentPassword);
            Controls.Add(newLabel);
            Controls.Add(_newPassword);
            Controls.Add(confirmLabel);
            Controls.Add(_confirmPassword);
            Controls.Add(_ok);
            Controls.Add(cancel);
        }

        private void ConfigurePasswordBox(TextBox box, string accessibleName, Point location)
        {
            box.Location = location;
            box.Width = 190;
            box.UseSystemPasswordChar = true;
            box.AccessibleName = accessibleName;
            box.TextChanged += (_, _) => UpdateOkState();
        }

        private void UpdateOkState()
        {
            _ok.Enabled = _currentPassword.Text.Length > 0
                && _newPassword.Text.Length > 0
                && _confirmPassword.Text.Length > 0;
        }

        private void OnOk(object? sender, EventArgs e)
        {
            var error = Validate(_currentPassword.Text, _newPassword.Text, _confirmPassword.Text);
            if (error is not null)
            {
                MessageBox.Show(this, error, HbText.Get(HbKeys.Tree.ChangePassword.Title), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (_currentPassword.Text.Length == 0)
                {
                    _currentPassword.Focus();
                }
                else if (_newPassword.Text.Length == 0)
                {
                    _newPassword.Focus();
                }
                else
                {
                    _confirmPassword.Focus();
                }

                return;
            }

            DialogResult = DialogResult.OK;
        }
    }
}
