using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class GroupMembershipRepository : Component, IGroupMembershipRepository
    {
        private readonly IHbSystemConnectionStringProvider _provider;

        [HbServiceRequired]
        public GroupMembershipRepository(IHbSystemConnectionStringProvider provider)
        {
            _provider = provider;
        }

        public async Task<IReadOnlyList<GroupMembership>> GetAllAsync()
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var rows = await db.GetTable<GroupMembershipRecord>().ToListAsync().ConfigureAwait(false);
            return rows.Select(ToDomain).ToList();
        }

        public async Task<GroupMembership?> FindAsync(int groupId, int subjectId)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<GroupMembershipRecord>()
                .Where(m => m.GroupId == groupId && m.SubjectId == subjectId)
                .ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<int> AddAsync(GroupMembership membership)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            return await db.DataConnection.InsertWithInt32IdentityAsync(new GroupMembershipRecord
            {
                GroupId = membership.GroupId,
                SubjectId = membership.SubjectId
            }).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<GroupMembershipRecord>()
                .Where(m => m.Id == id)
                .DeleteAsync().ConfigureAwait(false);
        }

        public async Task RemoveBySubjectAsync(int subjectId)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<GroupMembershipRecord>()
                .Where(m => m.SubjectId == subjectId || m.GroupId == subjectId)
                .DeleteAsync().ConfigureAwait(false);
        }

        private static GroupMembership ToDomain(GroupMembershipRecord record)
        {
            return new GroupMembership
            {
                Id = record.Id,
                GroupId = record.GroupId,
                SubjectId = record.SubjectId
            };
        }
    }
}
