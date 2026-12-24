using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using HB.Abstracts;
using HB.Contracts;
using HB.Domain;
using HB.Localization;

namespace HB.Application
{
    public sealed class AuthenticationService : Component, IAuthenticationService
    {
        private readonly ISubjectRepository _subjects;
        private readonly IGroupMembershipRepository _memberships;
        private readonly IPasswordHasher _hasher;

        [HbServiceRequired]
        public AuthenticationService(ISubjectRepository subjects, IGroupMembershipRepository memberships, IPasswordHasher hasher)
        {
            _subjects = subjects;
            _memberships = memberships;
            _hasher = hasher;
        }

        public async Task<IHbPrincipal> AuthenticateAsync(string userName, string password)
        {
            var subject = await _subjects.FindByNameAsync(userName).ConfigureAwait(false);
            if (subject is null || subject.Type != SubjectType.User)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.InvalidCredentials));
            }

            if (string.IsNullOrEmpty(subject.PasswordHash) || !_hasher.Verify(password, subject.PasswordHash))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.InvalidCredentials));
            }

            return await ResolvePrincipalAsync(subject).ConfigureAwait(false);
        }

        public async Task<IHbPrincipal> ResolveAsync(string userName)
        {
            var subject = await _subjects.FindByNameAsync(userName).ConfigureAwait(false);
            if (subject is null || subject.Type != SubjectType.User)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.UserNotFound));
            }

            return await ResolvePrincipalAsync(subject).ConfigureAwait(false);
        }

        public async Task ChangePasswordAsync(string userName, string currentPassword, string newPassword)
        {
            var subject = await _subjects.FindByNameAsync(userName).ConfigureAwait(false);
            if (subject is null || subject.Type != SubjectType.User
                || string.IsNullOrEmpty(subject.PasswordHash)
                || !_hasher.Verify(currentPassword ?? string.Empty, subject.PasswordHash))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.WrongCurrentPassword));
            }

            if (string.IsNullOrEmpty(newPassword))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.NewPasswordEmpty));
            }

            await _subjects.UpdatePasswordAsync(subject.Id, _hasher.Hash(newPassword)).ConfigureAwait(false);
        }

        private async Task<IHbPrincipal> ResolvePrincipalAsync(Subject subject)
        {
            var subjects = await _subjects.GetAllAsync().ConfigureAwait(false);
            var memberships = await _memberships.GetAllAsync().ConfigureAwait(false);
            return new HbPrincipal(subject.Name, ResolveRoles(subject, subjects, memberships), ComputeSecurityStamp(subject.PasswordHash));
        }

        private static string ComputeSecurityStamp(string? passwordHash)
        {
            if (string.IsNullOrEmpty(passwordHash))
            {
                return string.Empty;
            }

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)));
        }

        private static IReadOnlyList<string> ResolveRoles(Subject subject, IReadOnlyList<Subject> subjects, IReadOnlyList<GroupMembership> memberships)
        {
            var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { subject.Name };
            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(subject.Id);

            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                if (!visited.Add(id))
                {
                    continue;
                }

                foreach (var membership in memberships)
                {
                    if (membership.SubjectId != id)
                    {
                        continue;
                    }

                    var group = subjects.FirstOrDefault(s => s.Id == membership.GroupId);
                    if (group is not null)
                    {
                        roles.Add(group.Name);
                    }

                    queue.Enqueue(membership.GroupId);
                }
            }

            return roles.ToList();
        }
    }
}
