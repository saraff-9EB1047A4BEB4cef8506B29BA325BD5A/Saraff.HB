using HB.Application;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AdminAclNodeTests
    {
        [Fact]
        public void AdminAclNode_MapsNamesKindSortsAndExposesCommands()
        {
            var admin = new FakeAdminService
            {
                Users = new[] { new AdminSubjectDto { Id = 2, Name = "Zoe" } },
                Groups = new[] { new AdminSubjectDto { Id = 1, Name = "admins" } },
                Tablespaces = new[]
                {
                    new AdminTablespaceDto { Id = 10, Name = "work" },
                    new AdminTablespaceDto { Id = 20, Name = "home" }
                },
                Acl = new[]
                {
                    new AdminAclDto { Id = 101, SubjectId = 2, ObjectId = 20, Permissions = 1 },
                    new AdminAclDto { Id = 102, SubjectId = 1, ObjectId = 10, Permissions = 0 },
                    new AdminAclDto { Id = 103, SubjectId = 99, ObjectId = 99, Permissions = 1 }
                }
            };
            var node = new AdminAclNode(admin);

            var commands = node.Commands.ToList();
            Assert.Contains(commands, c => c is GrantAclCommand);
            Assert.Contains(commands, c => c is RefreshCommand);

            var children = node.GetChildren().Cast<AdminAclEntryNode>().ToList();
            Assert.Equal(3, children.Count);
            Assert.Equal(new[] { "#99", "admins", "Zoe" }, children.Select(c => c.Subject));
            Assert.Equal("Zoe → home", children[2].Name);
            Assert.Equal("разрешено", children[2].Value);
            Assert.Equal(HbIcons.User, children[2].ImageKey);
            Assert.Equal((101, 2, 20), (children[2].EntryId, children[2].SubjectId, children[2].ObjectId));

            var groupEntry = children[1];
            Assert.True(groupEntry.IsGroup);
            Assert.Equal(HbIcons.Group, groupEntry.ImageKey);
            Assert.Equal("admins → work", groupEntry.Name);
            Assert.Equal("запрещено", groupEntry.Value);
            Assert.Equal((102, 1, 10), (groupEntry.EntryId, groupEntry.SubjectId, groupEntry.ObjectId));
            Assert.Same(admin, groupEntry.Admin);

            var revoke = Assert.Single(groupEntry.Commands);
            Assert.IsType<RevokeAclCommand>(revoke);
            Assert.Equal("Отозвать доступ", revoke.Name);

            var unknown = children[0];
            Assert.False(unknown.IsGroup);
            Assert.Equal("#99 → #99", unknown.Name);
            Assert.Equal(HbIcons.User, unknown.ImageKey);
        }

        [Fact]
        public void AclGrantDialog_EnablesOkOnlyAfterSelection()
        {
            RunSta(() =>
            {
                var subjects = new[]
                {
                    new AclGrantDialog.SubjectOption(1, "admins", true),
                    new AclGrantDialog.SubjectOption(2, "Zoe", false)
                };
                var tablespaces = new[] { new AclGrantDialog.TablespaceOption(10, "work") };
                using var dialog = new AclGrantDialog(subjects, tablespaces);
                var subject = Assert.Single(dialog.Controls.OfType<ComboBox>(), c => c.AccessibleName == "Субъект");
                var tablespace = Assert.Single(dialog.Controls.OfType<ComboBox>(), c => c.AccessibleName == "Табличное пространство");
                var ok = Assert.Single(dialog.Controls.OfType<Button>(), b => b.AccessibleName == "OK");

                Assert.Same(ok, dialog.AcceptButton);
                Assert.False(ok.Enabled);
                Assert.Null(dialog.SelectedSubjectId);
                Assert.Null(dialog.SelectedTablespaceId);

                subject.SelectedIndex = 1;
                Assert.False(ok.Enabled);
                Assert.Equal(2, dialog.SelectedSubjectId);

                tablespace.SelectedIndex = 0;
                Assert.True(ok.Enabled);
                Assert.Equal(10, dialog.SelectedTablespaceId);
            });
        }

        private static readonly object InitGate = new();
        private static bool _initialized;

        private static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    lock (InitGate)
                    {
                        if (!_initialized)
                        {
                            System.Windows.Forms.Application.EnableVisualStyles();
                            _initialized = true;
                        }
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

        private sealed class FakeAdminService : IHbAdminService
        {
            public IReadOnlyList<AdminSubjectDto> Users { get; set; } = Array.Empty<AdminSubjectDto>();

            public IReadOnlyList<AdminSubjectDto> Groups { get; set; } = Array.Empty<AdminSubjectDto>();

            public IReadOnlyList<AdminTablespaceDto> Tablespaces { get; set; } = Array.Empty<AdminTablespaceDto>();

            public IReadOnlyList<AdminAclDto> Acl { get; set; } = Array.Empty<AdminAclDto>();

            public Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync() => Task.FromResult(Users);

            public Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync() => Task.FromResult(Groups);

            public Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync() => Task.FromResult<IReadOnlyList<AdminMembershipDto>>(Array.Empty<AdminMembershipDto>());

            public Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync() => Task.FromResult(Tablespaces);

            public Task<IReadOnlyList<AdminAclDto>> GetAclAsync() => Task.FromResult(Acl);

            public Task<AdminAclDto> GrantAclAsync(int subjectId, int objectId, int permissions) => throw new NotSupportedException();

            public Task RevokeAclAsync(int id) => throw new NotSupportedException();

            public Task<AdminSubjectDto> CreateUserAsync(string name, string password) => throw new NotSupportedException();

            public Task<AdminSubjectDto> CreateGroupAsync(string name) => throw new NotSupportedException();

            public Task<AdminMembershipDto> AddMembershipAsync(int groupId, int subjectId) => throw new NotSupportedException();

            public Task RemoveMembershipAsync(int id) => throw new NotSupportedException();

            public Task RemoveSubjectAsync(int id) => throw new NotSupportedException();

            public Task ResetPasswordAsync(int id, string newPassword) => throw new NotSupportedException();

            public Task<AdminTablespaceDto> CreateTablespaceAsync(string name) => throw new NotSupportedException();

            public Task DeleteTablespaceAsync(int id) => throw new NotSupportedException();
        }
    }
}
