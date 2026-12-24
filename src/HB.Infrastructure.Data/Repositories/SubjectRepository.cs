using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class SubjectRepository : Component, ISubjectRepository
    {
        private readonly IHbSystemConnectionStringProvider _provider;

        [HbServiceRequired]
        public SubjectRepository(IHbSystemConnectionStringProvider provider)
        {
            _provider = provider;
        }

        public async Task<IReadOnlyList<Subject>> GetAllAsync()
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var rows = await db.GetTable<SubjectRecord>().ToListAsync().ConfigureAwait(false);
            return rows.Select(ToDomain).ToList();
        }

        public async Task<Subject?> FindByNameAsync(string name)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<SubjectRecord>().Where(r => r.Name == name).ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<Subject?> FindByIdAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<SubjectRecord>().Where(r => r.Id == id).ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<int> AddAsync(Subject subject)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            return await db.DataConnection.InsertWithInt32IdentityAsync(new SubjectRecord
            {
                Name = subject.Name,
                Type = (byte)subject.Type,
                Description = subject.Description,
                PasswordHash = subject.PasswordHash
            }).ConfigureAwait(false);
        }

        public async Task RemoveAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<SubjectRecord>().Where(r => r.Id == id).DeleteAsync().ConfigureAwait(false);
        }

        public async Task UpdatePasswordAsync(int id, string passwordHash)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<SubjectRecord>().Where(r => r.Id == id)
                .Set(r => r.PasswordHash, passwordHash)
                .UpdateAsync().ConfigureAwait(false);
        }

        private static Subject ToDomain(SubjectRecord record)
        {
            return new Subject
            {
                Id = record.Id,
                Name = record.Name,
                Type = (SubjectType)record.Type,
                Description = record.Description,
                PasswordHash = record.PasswordHash
            };
        }
    }
}
