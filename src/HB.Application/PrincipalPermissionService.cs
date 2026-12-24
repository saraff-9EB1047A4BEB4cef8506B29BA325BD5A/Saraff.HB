using System.ComponentModel;
using HB.Abstracts;
using HB.Contracts;

namespace HB.Application
{
    public sealed class PrincipalPermissionService : Component, IPermissionService
    {
        private readonly IHbSessionContext _context;

        [HbServiceRequired]
        public PrincipalPermissionService(IHbSessionContext context)
        {
            _context = context;
        }

        public bool IsAllowed(string role)
        {
            return _context.Principal.IsInRole(role);
        }
    }
}
