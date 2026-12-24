using HB.Domain;

namespace HB.Application
{
    public interface IGroupMembershipRepository
    {
        Task<IReadOnlyList<GroupMembership>> GetAllAsync();

        Task<GroupMembership?> FindAsync(int groupId, int subjectId);

        Task<int> AddAsync(GroupMembership membership);

        Task DeleteAsync(int id);

        Task RemoveBySubjectAsync(int subjectId);
    }
}
