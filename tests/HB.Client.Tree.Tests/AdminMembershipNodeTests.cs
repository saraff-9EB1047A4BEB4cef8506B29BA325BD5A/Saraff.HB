using HB.Application;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class AdminMembershipNodeTests
    {
        [Fact]
        public void AdminGroupsNode_BuildsMembershipChildrenAndCommands()
        {
            var admin = new FakeAdminService
            {
                Users = new[]
                {
                    new AdminSubjectDto { Id = 2, Name = "Zoe" },
                    new AdminSubjectDto { Id = 3, Name = "Ann" }
                },
                Groups = new[]
                {
                    new AdminSubjectDto { Id = 1, Name = "admins" },
                    new AdminSubjectDto { Id = 4, Name = "inner" }
                },
                Memberships = new[]
                {
                    new AdminMembershipDto { Id = 10, GroupId = 1, SubjectId = 2 },
                    new AdminMembershipDto { Id = 11, GroupId = 1, SubjectId = 4 },
                    new AdminMembershipDto { Id = 12, GroupId = 1, SubjectId = 99 }
                }
            };
            var groupsNode = new AdminGroupsNode(admin);
            var groupNode = groupsNode.GetChildren().Cast<AdminGroupNode>().Single(g => g.SubjectId == 1);

            Assert.Equal("участники: Zoe, inner, #99", groupNode.Value);
            Assert.True(groupNode.HasChilds);
            var commands = groupNode.Commands.ToList();
            Assert.Contains(commands, c => c is AddGroupMemberCommand);
            Assert.Contains(commands, c => c is RemoveSubjectCommand);
            Assert.Contains(commands, c => c is RefreshCommand);

            var children = groupNode.GetChildren().Cast<AdminMembershipNode>().ToList();
            Assert.Equal(new[] { "#99", "inner", "Zoe" }, children.Select(c => c.Name));

            var unknown = children[0];
            Assert.False(unknown.SubjectIsGroup);
            Assert.Equal(HbIcons.User, unknown.ImageKey);
            Assert.Equal("пользователь", unknown.Value);
            Assert.Equal((12, 1, 99), (unknown.MembershipId, unknown.GroupId, unknown.SubjectId));

            var inner = children[1];
            Assert.True(inner.SubjectIsGroup);
            Assert.Equal(HbIcons.Group, inner.ImageKey);
            Assert.Equal("группа", inner.Value);
            Assert.Equal("admins", inner.GroupName);
            Assert.Equal("inner", inner.SubjectName);
            Assert.Equal((11, 1, 4), (inner.MembershipId, inner.GroupId, inner.SubjectId));
            Assert.Same(admin, inner.Admin);
            var remove = Assert.Single(inner.Commands);
            Assert.IsType<RemoveMembershipCommand>(remove);
            Assert.Equal("Исключить из группы", remove.Name);

            var zoe = children[2];
            Assert.Equal(HbIcons.User, zoe.ImageKey);
            Assert.Equal("пользователь", zoe.Value);
            Assert.Equal("Zoe", zoe.SubjectName);
            Assert.Equal((10, 1, 2), (zoe.MembershipId, zoe.GroupId, zoe.SubjectId));
        }

        [Fact]
        public void AdminUsersNode_BuildsGroupMembershipChildrenAndCommands()
        {
            var admin = new FakeAdminService
            {
                Users = new[] { new AdminSubjectDto { Id = 2, Name = "Zoe" } },
                Groups = new[]
                {
                    new AdminSubjectDto { Id = 1, Name = "admins" },
                    new AdminSubjectDto { Id = 4, Name = "inner" }
                },
                Memberships = new[]
                {
                    new AdminMembershipDto { Id = 10, GroupId = 1, SubjectId = 2 },
                    new AdminMembershipDto { Id = 11, GroupId = 4, SubjectId = 2 }
                }
            };
            var usersNode = new AdminUsersNode(admin);
            var userNode = Assert.IsType<AdminUserNode>(Assert.Single(usersNode.GetChildren()));

            Assert.True(userNode.HasChilds);
            Assert.Contains(userNode.Commands, c => c is AddUserToGroupCommand);
            var children = userNode.GetChildren().Cast<AdminMembershipNode>().ToList();
            Assert.Equal(new[] { "admins", "inner" }, children.Select(c => c.Name));

            var admins = children[0];
            Assert.Equal(HbIcons.Group, admins.ImageKey);
            Assert.Equal("группа", admins.Value);
            Assert.Equal("admins", admins.GroupName);
            Assert.Equal("Zoe", admins.SubjectName);
            Assert.False(admins.SubjectIsGroup);
            Assert.Equal((10, 1, 2), (admins.MembershipId, admins.GroupId, admins.SubjectId));
            Assert.IsType<RemoveMembershipCommand>(Assert.Single(admins.Commands));
        }

        [Fact]
        public void MembershipDialog_EnablesOkOnlyAfterSelection()
        {
            RunSta(() =>
            {
                var options = new[]
                {
                    new MembershipDialog.Option(1, "Группа: admins"),
                    new MembershipDialog.Option(2, "Группа: inner")
                };
                using var dialog = new MembershipDialog("Добавить в группу", "Группа", options);
                var combo = Assert.Single(dialog.Controls.OfType<ComboBox>(), c => c.AccessibleName == "Выбор");
                var ok = Assert.Single(dialog.Controls.OfType<Button>(), b => b.AccessibleName == "OK");

                Assert.Same(ok, dialog.AcceptButton);
                Assert.False(ok.Enabled);
                Assert.Null(dialog.SelectedId);

                combo.SelectedIndex = 1;
                Assert.True(ok.Enabled);
                Assert.Equal(2, dialog.SelectedId);
            });
        }

        [Fact]
        public void MembershipCommandHelper_DetectsCycles()
        {
            var memberships = new[]
            {
                new AdminMembershipDto { Id = 1, GroupId = 1, SubjectId = 2 },
                new AdminMembershipDto { Id = 2, GroupId = 2, SubjectId = 3 }
            };

            Assert.True(MembershipCommandHelper.CreatesCycle(memberships, 1, 1));
            Assert.True(MembershipCommandHelper.CreatesCycle(memberships, 3, 1));
            Assert.False(MembershipCommandHelper.CreatesCycle(memberships, 1, 3));
            Assert.False(MembershipCommandHelper.CreatesCycle(memberships, 1, 4));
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

            public IReadOnlyList<AdminMembershipDto> Memberships { get; set; } = Array.Empty<AdminMembershipDto>();

            public Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync() => Task.FromResult(Users);

            public Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync() => Task.FromResult(Groups);

            public Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync() => Task.FromResult(Memberships);

            public Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync() => Task.FromResult<IReadOnlyList<AdminTablespaceDto>>(Array.Empty<AdminTablespaceDto>());

            public Task<IReadOnlyList<AdminAclDto>> GetAclAsync() => Task.FromResult<IReadOnlyList<AdminAclDto>>(Array.Empty<AdminAclDto>());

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
