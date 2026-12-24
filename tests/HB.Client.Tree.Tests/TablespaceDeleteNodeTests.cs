using HB.Application;
using HB.Client.Tree.Commands;
using HB.Client.Tree.ComponentModel;
using HB.Client.Tree.Nodes;
using HB.Contracts;
using Xunit;

namespace HB.Client.Tree.Tests
{
    public sealed class TablespaceDeleteNodeTests
    {
        [Fact]
        public void TablespaceNode_ShowsDeleteCommandOnlyForRoot()
        {
            using var rootContext = new HbTreeContext(
                new FakeSessionFactory(),
                "ADMIN",
                "pass",
                new LoginInfo { Roles = new[] { "root" }, Tablespaces = new[] { "work" } });
            var rootNode = new TablespaceNode("work") { Context = rootContext };
            var command = Assert.Single(rootNode.Commands);
            Assert.IsType<DeleteTablespaceCommand>(command);
            Assert.Equal("Удалить", command.Name);
            Assert.Equal(HbIcons.Delete, command.ImageKey);
            Assert.Equal("work", rootNode.TablespaceName);

            using var userContext = new HbTreeContext(
                new FakeSessionFactory(),
                "reader",
                "pass",
                new LoginInfo { Roles = Array.Empty<string>(), Tablespaces = new[] { "work" } });
            var userNode = new TablespaceNode("work") { Context = userContext };
            Assert.Empty(userNode.Commands);
        }

        [Fact]
        public void AdminTablespaceInfoNode_ExposesIdentityAndDeleteCommand()
        {
            var admin = new FakeAdminService
            {
                Tablespaces = new[]
                {
                    new AdminTablespaceDto { Id = 42, Name = "work", ConnectionString = "cs" }
                }
            };
            var container = new AdminTablespacesNode(admin);
            var node = Assert.IsType<AdminTablespaceInfoNode>(Assert.Single(container.GetChildren()));

            Assert.Same(admin, node.Admin);
            Assert.Equal(42, node.TablespaceId);
            Assert.Equal("work", node.TablespaceName);
            Assert.Equal("cs", node.Comment);
            var command = Assert.Single(node.Commands);
            Assert.IsType<DeleteTablespaceCommand>(command);
            Assert.Equal("Удалить", command.Name);
            Assert.Equal(HbIcons.Delete, command.ImageKey);
        }

        [Fact]
        public void RemoveTablespace_ClearsLoginListAndDisposesCachedSession()
        {
            var factory = new FakeSessionFactory();
            var login = new LoginInfo { Roles = new[] { "root" }, Tablespaces = new[] { "work", "other" } };
            using var context = new HbTreeContext(factory, "ADMIN", "pass", login);
            var session = context.GetSession("work");

            context.RemoveTablespace("WORK");

            Assert.DoesNotContain("work", context.Tablespaces);
            Assert.Contains("other", context.Tablespaces);
            Assert.True(((FakeSession)session).Disposed);
        }

        private sealed class FakeSession : IHbSession
        {
            public bool Disposed { get; private set; }

            public object GetService(Type serviceType) => throw new NotSupportedException();

            public void Dispose() => Disposed = true;
        }

        private sealed class FakeSessionFactory : IHbSessionFactory
        {
            public IHbSession Open(string userName, string password, string tablespace) => new FakeSession();

            public IHbSession OpenTrusted(string userName, string tablespace) => new FakeSession();

            public LoginInfo Login(string userName, string password) => new LoginInfo();

            public object GetSystemService(Type serviceType) => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }

        private sealed class FakeAdminService : IHbAdminService
        {
            public IReadOnlyList<AdminTablespaceDto> Tablespaces { get; set; } = Array.Empty<AdminTablespaceDto>();

            public Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync() => Task.FromResult<IReadOnlyList<AdminSubjectDto>>(Array.Empty<AdminSubjectDto>());

            public Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync() => Task.FromResult<IReadOnlyList<AdminSubjectDto>>(Array.Empty<AdminSubjectDto>());

            public Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync() => Task.FromResult<IReadOnlyList<AdminMembershipDto>>(Array.Empty<AdminMembershipDto>());

            public Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync() => Task.FromResult(Tablespaces);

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
