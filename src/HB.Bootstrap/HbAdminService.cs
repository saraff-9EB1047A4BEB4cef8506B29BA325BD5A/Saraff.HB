using System.ComponentModel;
using System.Text;
using HB.Abstracts;
using HB.Application;
using HB.Contracts;
using HB.Domain;
using HB.Infrastructure.Data.Migration;
using HB.Localization;
using Microsoft.Data.SqlClient;

namespace HB.Bootstrap
{
    [HbProxyRequired]
    [HbRequiresRole("root")]
    public sealed class HbAdminService : Component, IHbAdminService
    {
        private readonly ISubjectRepository _subjects;
        private readonly IGroupMembershipRepository _memberships;
        private readonly ITablespaceRepository _tablespaces;
        private readonly IAclRepository _acl;
        private readonly IPasswordHasher _hasher;
        private readonly IHbSystemConnectionStringProvider _systemConnection;
        private readonly IHbDataDirectoryProvider _dataDirectory;

        [HbServiceRequired]
        public HbAdminService(
            ISubjectRepository subjects,
            IGroupMembershipRepository memberships,
            ITablespaceRepository tablespaces,
            IAclRepository acl,
            IPasswordHasher hasher,
            IHbSystemConnectionStringProvider systemConnection,
            IHbDataDirectoryProvider dataDirectory)
        {
            _subjects = subjects;
            _memberships = memberships;
            _tablespaces = tablespaces;
            _acl = acl;
            _hasher = hasher;
            _systemConnection = systemConnection;
            _dataDirectory = dataDirectory;
        }

        public async Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync()
        {
            var subjects = await _subjects.GetAllAsync().ConfigureAwait(false);
            return subjects.Where(s => s.Type == SubjectType.User).Select(ToSubjectDto).ToList();
        }

        public async Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync()
        {
            var subjects = await _subjects.GetAllAsync().ConfigureAwait(false);
            return subjects.Where(s => s.Type == SubjectType.Group).Select(ToSubjectDto).ToList();
        }

        public async Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync()
        {
            var memberships = await _memberships.GetAllAsync().ConfigureAwait(false);
            return memberships.Select(ToMembershipDto).ToList();
        }

        public async Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync()
        {
            var tablespaces = await _tablespaces.GetAllAsync().ConfigureAwait(false);
            return tablespaces.Select(t => new AdminTablespaceDto { Id = t.Id, Name = t.Name, ConnectionString = t.ConnectionString }).ToList();
        }

        public async Task<IReadOnlyList<AdminAclDto>> GetAclAsync()
        {
            var acl = await _acl.GetAllAsync().ConfigureAwait(false);
            return acl.Select(ToAclDto).ToList();
        }

        public async Task<AdminAclDto> GrantAclAsync(int subjectId, int objectId, int permissions)
        {
            if (permissions <= 0)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Admin.PermissionsRequired));
            }

            _ = await _subjects.FindByIdAsync(subjectId).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Admin.SubjectNotFound));
            _ = await _tablespaces.FindByIdAsync(objectId).ConfigureAwait(false)
                ?? throw new HbException(HbText.Get(HbKeys.Errors.Admin.TablespaceNotFound));

            var existing = await _acl.FindAsync(subjectId, objectId).ConfigureAwait(false);
            if (existing is not null)
            {
                if (existing.Permissions != permissions)
                {
                    existing.Permissions = permissions;
                    await _acl.UpdateAsync(existing).ConfigureAwait(false);
                }

                return ToAclDto(existing);
            }

            var entry = new AclEntry { SubjectId = subjectId, ObjectId = objectId, Permissions = permissions };
            try
            {
                entry.Id = await _acl.AddAsync(entry).ConfigureAwait(false);
                return ToAclDto(entry);
            }
            catch (SqlException ex) when (ex.Number == 2601 || ex.Number == 2627)
            {
                var concurrent = await _acl.FindAsync(subjectId, objectId).ConfigureAwait(false);
                if (concurrent is null)
                {
                    throw;
                }

                if (concurrent.Permissions != permissions)
                {
                    concurrent.Permissions = permissions;
                    await _acl.UpdateAsync(concurrent).ConfigureAwait(false);
                }

                return ToAclDto(concurrent);
            }
        }

        public Task RevokeAclAsync(int id) => _acl.DeleteAsync(id);

        public async Task<AdminSubjectDto> CreateUserAsync(string name, string password)
        {
            var id = await _subjects.AddAsync(new Subject { Name = name, Type = SubjectType.User, PasswordHash = _hasher.Hash(password) }).ConfigureAwait(false);
            return new AdminSubjectDto { Id = id, Name = name };
        }

        public async Task<AdminSubjectDto> CreateGroupAsync(string name)
        {
            var id = await _subjects.AddAsync(new Subject { Name = name, Type = SubjectType.Group, PasswordHash = null }).ConfigureAwait(false);
            return new AdminSubjectDto { Id = id, Name = name };
        }

        public async Task<AdminMembershipDto> AddMembershipAsync(int groupId, int subjectId)
        {
            var group = await _subjects.FindByIdAsync(groupId).ConfigureAwait(false);
            if (group is null || group.Type != SubjectType.Group)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.GroupNotFound));
            }

            var subject = await _subjects.FindByIdAsync(subjectId).ConfigureAwait(false);
            if (subject is null)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Admin.SubjectNotFound));
            }

            if (subjectId == groupId)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Admin.SelfMembership));
            }

            var existing = await _memberships.FindAsync(groupId, subjectId).ConfigureAwait(false);
            if (existing is not null)
            {
                return ToMembershipDto(existing);
            }

            if (subject.Type == SubjectType.Group)
            {
                var memberships = await _memberships.GetAllAsync().ConfigureAwait(false);
                if (CreatesCycle(memberships, groupId, subjectId))
                {
                    throw new HbException(HbText.Get(HbKeys.Errors.Admin.MembershipCycle));
                }
            }

            var membership = new GroupMembership { GroupId = groupId, SubjectId = subjectId };
            try
            {
                membership.Id = await _memberships.AddAsync(membership).ConfigureAwait(false);
                return ToMembershipDto(membership);
            }
            catch (SqlException ex) when (ex.Number == 2601 || ex.Number == 2627)
            {
                var concurrent = await _memberships.FindAsync(groupId, subjectId).ConfigureAwait(false);
                if (concurrent is null)
                {
                    throw;
                }

                return ToMembershipDto(concurrent);
            }
        }

        public Task RemoveMembershipAsync(int id) => _memberships.DeleteAsync(id);

        public async Task RemoveSubjectAsync(int id)
        {
            await _memberships.RemoveBySubjectAsync(id).ConfigureAwait(false);
            await _acl.RemoveBySubjectAsync(id).ConfigureAwait(false);
            await _subjects.RemoveAsync(id).ConfigureAwait(false);
        }

        public async Task ResetPasswordAsync(int id, string newPassword)
        {
            await _subjects.UpdatePasswordAsync(id, _hasher.Hash(newPassword)).ConfigureAwait(false);
        }

        public async Task<AdminTablespaceDto> CreateTablespaceAsync(string name)
        {
            var systemConnectionString = _systemConnection.GetSystemConnectionString();
            var catalog = "HB_" + Sanitize(name);
            var master = DeriveMaster(systemConnectionString);
            var dataDir = _dataDirectory.GetDataDirectory();
            Directory.CreateDirectory(dataDir);

            new DbMigrator(master, catalog, Path.Combine(dataDir, catalog + ".mdf"), Path.Combine(dataDir, catalog + "_log.ldf")).Migrate();

            var server = DeriveServer(systemConnectionString);
            var connectionString = $"Server={server};Database={catalog};Integrated Security=true;TrustServerCertificate=true";
            var id = await _tablespaces.AddAsync(new Tablespace { Name = name, ConnectionString = connectionString }).ConfigureAwait(false);
            return new AdminTablespaceDto { Id = id, Name = name, ConnectionString = connectionString };
        }

        public async Task DeleteTablespaceAsync(int id)
        {
            var tablespace = await _tablespaces.FindByIdAsync(id).ConfigureAwait(false);
            if (tablespace is null)
            {
                return;
            }

            var systemConnectionString = _systemConnection.GetSystemConnectionString();
            var systemBuilder = new SqlConnectionStringBuilder(systemConnectionString);
            var connectionString = string.IsNullOrWhiteSpace(tablespace.ConnectionString)
                ? $"Server={DeriveServer(systemConnectionString)};Database={tablespace.Name};Integrated Security=true;TrustServerCertificate=true"
                : tablespace.ConnectionString;

            SqlConnectionStringBuilder builder;
            try
            {
                builder = new SqlConnectionStringBuilder(connectionString);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException)
            {
                throw new HbException(HbText.Format(HbKeys.Errors.Admin.TablespaceConnectionInvalid, tablespace.Name), ex);
            }

            var databaseName = builder.InitialCatalog;
            if (!string.IsNullOrWhiteSpace(databaseName))
            {
                if (IsSystemDatabaseName(databaseName)
                    || string.Equals(databaseName, systemBuilder.InitialCatalog, StringComparison.OrdinalIgnoreCase))
                {
                    throw new HbException(HbText.Get(HbKeys.Errors.Admin.DeleteSystemDatabase));
                }

                try
                {
                    DropDatabaseIfExists(builder.ConnectionString, databaseName);
                }
                catch (SqlException ex)
                {
                    throw new HbException(HbText.Format(HbKeys.Errors.Admin.DropDatabaseFailed, databaseName, ex.Message), ex);
                }
            }

            await _acl.RemoveByObjectAsync(id).ConfigureAwait(false);
            await _tablespaces.RemoveAsync(id).ConfigureAwait(false);
        }

        private static bool IsSystemDatabaseName(string name)
        {
            return string.Equals(name, "master", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "model", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "msdb", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "tempdb", StringComparison.OrdinalIgnoreCase);
        }

        private static void DropDatabaseIfExists(string connectionString, string databaseName)
        {
            using var connection = new SqlConnection(DeriveMaster(connectionString));
            connection.Open();

            using (var exists = new SqlCommand("SELECT DB_ID(@name)", connection))
            {
                exists.Parameters.AddWithValue("@name", databaseName);
                var result = exists.ExecuteScalar();
                if (result is null || result == DBNull.Value)
                {
                    return;
                }
            }

            var escaped = databaseName.Replace("]", "]]");
            using var command = new SqlCommand(
                "ALTER DATABASE [" + escaped + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + escaped + "];",
                connection)
            {
                CommandTimeout = 60
            };
            command.ExecuteNonQuery();
        }

        private static AdminSubjectDto ToSubjectDto(Subject subject) => new() { Id = subject.Id, Name = subject.Name };

        private static AdminMembershipDto ToMembershipDto(GroupMembership membership) => new()
        {
            Id = membership.Id,
            GroupId = membership.GroupId,
            SubjectId = membership.SubjectId
        };

        private static bool CreatesCycle(IReadOnlyList<GroupMembership> memberships, int groupId, int subjectId)
        {
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(groupId);

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (!visited.Add(current))
                {
                    continue;
                }

                if (current == subjectId)
                {
                    return true;
                }

                foreach (var membership in memberships)
                {
                    if (membership.SubjectId == current)
                    {
                        queue.Enqueue(membership.GroupId);
                    }
                }
            }

            return false;
        }

        private static AdminAclDto ToAclDto(AclEntry entry) => new()
        {
            Id = entry.Id,
            SubjectId = entry.SubjectId,
            ObjectId = entry.ObjectId,
            Permissions = entry.Permissions
        };

        private static string Sanitize(string name)
        {
            var builder = new StringBuilder();
            foreach (var c in name)
            {
                builder.Append(char.IsLetterOrDigit(c) ? c : '_');
            }

            return builder.Length == 0 ? "unnamed" : builder.ToString();
        }

        private static string DeriveMaster(string systemConnectionString)
        {
            var builder = new SqlConnectionStringBuilder(systemConnectionString)
            {
                InitialCatalog = string.Empty
            };
            return builder.ConnectionString;
        }

        private static string DeriveServer(string systemConnectionString)
        {
            var builder = new SqlConnectionStringBuilder(systemConnectionString);
            return string.IsNullOrWhiteSpace(builder.DataSource) ? @"(localdb)\MSSQLLocalDB" : builder.DataSource;
        }
    }
}
