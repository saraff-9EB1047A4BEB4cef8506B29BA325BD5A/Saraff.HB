using HB.Domain;

namespace HB.Application
{
    public interface IAclRepository
    {
        Task<IReadOnlyList<AclEntry>> GetAllAsync();

        Task<AclEntry?> FindAsync(int subjectId, int objectId);

        Task<int> AddAsync(AclEntry entry);

        Task UpdateAsync(AclEntry entry);

        Task DeleteAsync(int id);

        Task RemoveBySubjectAsync(int subjectId);

        Task RemoveByObjectAsync(int objectId);
    }
}
