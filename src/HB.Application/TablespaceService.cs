using System.ComponentModel;
using HB.Abstracts;
using HB.Contracts;
using HB.Domain;

namespace HB.Application
{
    public sealed class TablespaceService : Component, ITablespaceService
    {
        private readonly ISubjectRepository _subjects;
        private readonly IGroupMembershipRepository _memberships;
        private readonly ITablespaceRepository _tablespaces;
        private readonly IAclRepository _acl;

        [HbServiceRequired]
        public TablespaceService(ISubjectRepository subjects, IGroupMembershipRepository memberships, ITablespaceRepository tablespaces, IAclRepository acl)
        {
            _subjects = subjects;
            _memberships = memberships;
            _tablespaces = tablespaces;
            _acl = acl;
        }

        public async Task<IReadOnlyList<Tablespace>> GetAvailableAsync(IHbPrincipal principal)
        {
            var tablespaces = await _tablespaces.GetAllAsync().ConfigureAwait(false);
            if (principal.IsInRole("root"))
            {
                return tablespaces;
            }

            var subject = await _subjects.FindByNameAsync(principal.Name).ConfigureAwait(false);
            if (subject is null)
            {
                return Array.Empty<Tablespace>();
            }

            var memberships = await _memberships.GetAllAsync().ConfigureAwait(false);
            var acl = await _acl.GetAllAsync().ConfigureAwait(false);

            var subjectIds = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(subject.Id);
            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                if (!subjectIds.Add(id))
                {
                    continue;
                }

                foreach (var membership in memberships)
                {
                    if (membership.SubjectId == id)
                    {
                        queue.Enqueue(membership.GroupId);
                    }
                }
            }

            var allowed = new HashSet<int>();
            foreach (var entry in acl)
            {
                if (subjectIds.Contains(entry.SubjectId) && entry.Permissions != 0)
                {
                    allowed.Add(entry.ObjectId);
                }
            }

            return tablespaces.Where(t => allowed.Contains(t.Id)).ToList();
        }
    }
}
