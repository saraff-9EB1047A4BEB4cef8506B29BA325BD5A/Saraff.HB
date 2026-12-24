using HB.Domain;

namespace HB.Application
{
    public interface ISubjectRepository
    {
        Task<IReadOnlyList<Subject>> GetAllAsync();

        Task<Subject?> FindByNameAsync(string name);

        Task<Subject?> FindByIdAsync(int id);

        Task<int> AddAsync(Subject subject);

        Task RemoveAsync(int id);

        Task UpdatePasswordAsync(int id, string passwordHash);
    }
}
