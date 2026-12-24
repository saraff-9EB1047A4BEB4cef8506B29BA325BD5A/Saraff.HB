using HB.Contracts;

namespace HB.Application
{
    public interface IHbAdminService
    {
        Task<IReadOnlyList<AdminSubjectDto>> GetUsersAsync();

        Task<IReadOnlyList<AdminSubjectDto>> GetGroupsAsync();

        Task<IReadOnlyList<AdminMembershipDto>> GetMembershipsAsync();

        Task<IReadOnlyList<AdminTablespaceDto>> GetTablespacesAsync();

        Task<IReadOnlyList<AdminAclDto>> GetAclAsync();

        Task<AdminAclDto> GrantAclAsync(int subjectId, int objectId, int permissions);

        Task RevokeAclAsync(int id);

        Task<AdminSubjectDto> CreateUserAsync(string name, string password);

        Task<AdminSubjectDto> CreateGroupAsync(string name);

        Task<AdminMembershipDto> AddMembershipAsync(int groupId, int subjectId);

        Task RemoveMembershipAsync(int id);

        Task RemoveSubjectAsync(int id);

        Task ResetPasswordAsync(int id, string newPassword);

        Task<AdminTablespaceDto> CreateTablespaceAsync(string name);

        Task DeleteTablespaceAsync(int id);
    }
}
