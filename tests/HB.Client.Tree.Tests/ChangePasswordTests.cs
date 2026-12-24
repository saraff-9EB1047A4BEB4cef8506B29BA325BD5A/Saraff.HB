using System.Drawing;
using HB.Application;
using HB.Client.Tree.ComponentModel;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class ChangePasswordTests
    {
        private static readonly object InitGate = new();

        [Theory]
        [InlineData("", "new", "new", "Введите текущий пароль.")]
        [InlineData("old", "", "", "Введите новый пароль.")]
        [InlineData("old", "new", "other", "Введённые пароли не совпадают.")]
        [InlineData("old", "new", null, "Введённые пароли не совпадают.")]
        public void Validate_ReturnsErrorForInvalidInput(string current, string newPassword, string? confirm, string expected)
        {
            Assert.Equal(expected, ChangePasswordDialog.Validate(current, newPassword, confirm));
        }

        [Theory]
        [InlineData("old", "new", "new")]
        [InlineData("old", "new with spaces", "new with spaces")]
        public void Validate_ReturnsNullForValidInput(string current, string newPassword, string confirm)
        {
            Assert.Null(ChangePasswordDialog.Validate(current, newPassword, confirm));
        }

        [Fact]
        public void Dialog_MasksFieldsAndEnablesOkWhenAllFieldsFilled()
        {
            RunSta(() =>
            {
                using var dialog = new ChangePasswordDialog
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-3000, -3000),
                    ShowInTaskbar = false
                };
                dialog.Show();
                System.Windows.Forms.Application.DoEvents();
                var boxes = dialog.Controls.OfType<TextBox>().OrderBy(t => t.Top).ToList();
                Assert.Equal(3, boxes.Count);
                Assert.All(boxes, box => Assert.True(box.UseSystemPasswordChar));
                Assert.Equal(new[] { "Текущий пароль", "Новый пароль", "Подтверждение нового пароля" },
                    boxes.Select(b => b.AccessibleName).ToArray());

                var ok = Assert.Single(dialog.Controls.OfType<Button>(), b => b.Text == "ОК");
                Assert.False(ok.Enabled);
                Assert.Same(ok, dialog.AcceptButton);
                Assert.Equal("Изменить пароль", dialog.Text);

                boxes[0].Text = "old";
                boxes[1].Text = "new";
                Assert.False(ok.Enabled);
                boxes[2].Text = "new";
                Assert.True(ok.Enabled);
                Assert.Equal("old", dialog.CurrentPassword);
                Assert.Equal("new", dialog.NewPassword);

                ok.PerformClick();
                Assert.Equal(DialogResult.OK, dialog.DialogResult);
            });
        }

        [Fact]
        public void Context_UpdatePassword_UsesNewPasswordForNewSessions()
        {
            var factory = new RecordingSessionFactory();
            using var context = new HbTreeContext(
                factory,
                "user",
                "old-pass",
                new LoginInfo { Roles = Array.Empty<string>(), Tablespaces = new[] { "first", "second" } });

            var first = context.GetSession("first");
            Assert.Equal(("first", "old-pass"), Assert.Single(factory.Opens));

            context.UpdatePassword("new-pass");
            var second = context.GetSession("second");

            Assert.Equal(2, factory.Opens.Count);
            Assert.Equal(("second", "new-pass"), factory.Opens[1]);
            Assert.Same(first, context.GetSession("first"));
            Assert.Equal(2, factory.Opens.Count);
            Assert.NotNull(second);
        }

        private static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    lock (InitGate)
                    {
                        System.Windows.Forms.Application.EnableVisualStyles();
                        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
                    }

                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error is not null)
            {
                throw new Exception("STA test failed: " + error.Message, error);
            }
        }

        private sealed class StubSession : IHbSession
        {
            public object GetService(Type serviceType) => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }

        private sealed class RecordingSessionFactory : IHbSessionFactory
        {
            public List<(string Tablespace, string Password)> Opens { get; } = new();

            public IHbSession Open(string userName, string password, string tablespace)
            {
                Opens.Add((tablespace, password));
                return new StubSession();
            }

            public IHbSession OpenTrusted(string userName, string tablespace) => new StubSession();

            public LoginInfo Login(string userName, string password) => new();

            public object GetSystemService(Type serviceType) => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }
}
