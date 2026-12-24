using HB.Domain;

namespace HB.Application
{
    public interface ITablespaceRepository
    {
        Task<IReadOnlyList<Tablespace>> GetAllAsync();

        Task<Tablespace?> FindByNameAsync(string name);

        Task<Tablespace?> FindByIdAsync(int id);

        Task<int> AddAsync(Tablespace tablespace);

        Task RemoveAsync(int id);
    }
}
