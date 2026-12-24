using System.ComponentModel;
using HB.Abstracts;
using HB.Application;
using HB.Domain;
using HB.Infrastructure.Data.Entities;
using LinqToDB;
using LinqToDB.Async;

namespace HB.Infrastructure.Data.Repositories
{
    public sealed class TablespaceRepository : Component, ITablespaceRepository
    {
        private readonly IHbSystemConnectionStringProvider _provider;

        [HbServiceRequired]
        public TablespaceRepository(IHbSystemConnectionStringProvider provider)
        {
            _provider = provider;
        }

        public async Task<IReadOnlyList<Tablespace>> GetAllAsync()
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var rows = await db.GetTable<TablespaceRecord>().ToListAsync().ConfigureAwait(false);
            return rows.Select(ToDomain).ToList();
        }

        public async Task<Tablespace?> FindByNameAsync(string name)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<TablespaceRecord>().Where(r => r.Name == name).ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<Tablespace?> FindByIdAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            var row = (await db.GetTable<TablespaceRecord>().Where(r => r.Id == id).ToListAsync().ConfigureAwait(false)).FirstOrDefault();
            return row is null ? null : ToDomain(row);
        }

        public async Task<int> AddAsync(Tablespace tablespace)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            return await db.DataConnection.InsertWithInt32IdentityAsync(new TablespaceRecord
            {
                Name = tablespace.Name,
                ConnectionString = tablespace.ConnectionString
            }).ConfigureAwait(false);
        }

        public async Task RemoveAsync(int id)
        {
            using var db = new HbDbConnection(_provider.GetSystemConnectionString());
            await db.GetTable<TablespaceRecord>()
                .Where(r => r.Id == id)
                .DeleteAsync().ConfigureAwait(false);
        }

        private static Tablespace ToDomain(TablespaceRecord record)
        {
            return new Tablespace
            {
                Id = record.Id,
                Name = record.Name,
                ConnectionString = record.ConnectionString
            };
        }
    }
}
