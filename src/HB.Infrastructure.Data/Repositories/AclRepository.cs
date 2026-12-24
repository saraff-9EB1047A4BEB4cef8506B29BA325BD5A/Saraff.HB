using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class AclRepository : Component, IAclRepository
    {
        private readonly IHbSystemConnectionStringProvider _provider;

        [HbServiceRequired]
        public AclRepository(IHbSystemConnectionStringProvider provider)
        {
            _provider = provider;
        }

        public async Task<IReadOnlyList<AclEntry>> GetAllAsync()
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var rows = await db.GetTable<AclRecord>().ToListAsync().ConfigureAwait(false);
            return rows.Select(ToDomain).ToList();
        }

        public async Task<AclEntry?> FindAsync(int subjectId, int objectId)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<AclRecord>()
                .Where(r => r.SubjectId == subjectId && r.ObjectId == objectId)
                .ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<int> AddAsync(AclEntry entry)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            return await db.DataConnection.InsertWithInt32IdentityAsync(ToRecord(entry)).ConfigureAwait(false);
        }

        public async Task UpdateAsync(AclEntry entry)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<AclRecord>()
                .Where(r => r.Id == entry.Id)
                .Set(r => r.Permissions, entry.Permissions)
                .UpdateAsync().ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<AclRecord>()
                .Where(r => r.Id == id)
                .DeleteAsync().ConfigureAwait(false);
        }

        public async Task RemoveBySubjectAsync(int subjectId)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<AclRecord>()
                .Where(r => r.SubjectId == subjectId)
                .DeleteAsync().ConfigureAwait(false);
        }

        public async Task RemoveByObjectAsync(int objectId)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<AclRecord>()
                .Where(r => r.ObjectId == objectId)
                .DeleteAsync().ConfigureAwait(false);
        }

        private static AclRecord ToRecord(AclEntry entry)
        {
            return new AclRecord
            {
                Id = entry.Id,
                SubjectId = entry.SubjectId,
                ObjectId = entry.ObjectId,
                Permissions = entry.Permissions
            };
        }

        private static AclEntry ToDomain(AclRecord record)
        {
            return new AclEntry
            {
                Id = record.Id,
                SubjectId = record.SubjectId,
                ObjectId = record.ObjectId,
                Permissions = record.Permissions
            };
        }
    }
}
