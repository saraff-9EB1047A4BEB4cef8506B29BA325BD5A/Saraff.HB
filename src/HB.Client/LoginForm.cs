using HB.Bootstrap;
using HB.Client.Tree.ComponentModel;
using HB.Contracts;
using HB.Localization;

namespace HB.Client
{
    public sealed class LoginForm : Form
    {
        private readonly IHbSessionFactory _factory;
        private readonly TextBox _user = new();
        private readonly TextBox _password = new() { UseSystemPasswordChar = true };
        private readonly TextBox _tablespace = new();

        public IHbSession? Session { get; private set; }

        public LoginForm(IHbSessionFactory factory, string user, string tablespace)
        {
            _factory = factory;
            _user.Text = user;
            _tablespace.Text = tablespace;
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
            ClientSize = new Size(380, 190);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(12) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));

            table.Controls.Add(new Label { Text = HbText.Get(HbKeys.Client.Login.User), TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
            table.Controls.Add(_user, 1, 0);
            table.Controls.Add(new Label { Text = HbText.Get(HbKeys.Client.Login.Password), TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
            table.Controls.Add(_password, 1, 1);
            table.Controls.Add(new Label { Text = HbText.Get(HbKeys.Client.Login.Tablespace), TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 2);
            table.Controls.Add(_tablespace, 1, 2);

            var ok = new Button { Text = HbText.Get(HbKeys.Client.Login.SignIn), DialogResult = DialogResult.OK, Dock = DockStyle.Fill };
            var cancel = new Button { Text = HbText.Get(HbKeys.Common.Cancel), DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            table.Controls.Add(buttons, 1, 3);

            ok.Click += OnOk;
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(table);
        }

        private void OnOk(object? sender, EventArgs e)
        {
            try
            {
                Session = _factory.Open(_user.Text, _password.Text, _tablespace.Text);
                DialogResult = DialogResult.OK;
            }
            catch (HbException ex)
            {
                MessageBox.Show(this, ex.Message, HbText.Get(HbKeys.Client.Login.ErrorTitle), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
