using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Contracts;

using HB.Localization;

namespace HB.Client.Tree
{
    public sealed class TreeLoginForm : Form
    {
        private readonly IHbSessionFactory _factory;
        private readonly TextBox _user = new();
        private readonly TextBox _password = new() { UseSystemPasswordChar = true };

        public LoginInfo? Login { get; private set; }

        public string UserName => _user.Text;

        public string Password => _password.Text;

        public TreeLoginForm(IHbSessionFactory factory, string user, string password)
        {
            _factory = factory;
            _user.Text = user;
            _password.Text = password;
            BuildLayout();
        }

        private void BuildLayout()
        {
            Text = HbProductInfo.LoginTitle;
            Icon = HbAppIcon.Load();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(360, 130);

            var userLabel = new Label { Text = HbText.Get(HbKeys.Tree.Login.User), Left = 16, Top = 20, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _user.Location = new Point(132, 17);
            _user.Width = 210;

            var passwordLabel = new Label { Text = HbText.Get(HbKeys.Tree.Login.Password), Left = 16, Top = 52, Width = 110, TextAlign = ContentAlignment.MiddleLeft };
            _password.Location = new Point(132, 49);
            _password.Width = 210;

            var ok = new Button { Text = HbText.Get(HbKeys.Tree.Login.SignIn), Left = 150, Top = 90, Width = 90 };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Left = 250, Top = 90, Width = 90 };

            ok.Click += OnOk;
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(userLabel);
            Controls.Add(_user);
            Controls.Add(passwordLabel);
            Controls.Add(_password);
            Controls.Add(ok);
            Controls.Add(cancel);
            ActiveControl = _password;
            Shown += (_, _) => _password.Focus();
        }

        private void OnOk(object? sender, EventArgs e)
        {
            try
            {
                Login = _factory.Login(_user.Text, _password.Text);
                DialogResult = DialogResult.OK;
            }
            catch (HbException ex)
            {
                MessageBox.Show(this, ex.Message, HbText.Get(HbKeys.Tree.Login.ErrorTitle), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
