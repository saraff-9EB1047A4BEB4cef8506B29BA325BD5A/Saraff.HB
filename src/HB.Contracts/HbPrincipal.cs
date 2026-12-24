namespace HB.Contracts
{
    public sealed class HbPrincipal : IHbPrincipal
    {
        private readonly HashSet<string> _roles;

        public HbPrincipal(string name, IEnumerable<string> roles, string? securityStamp = null)
        {
            Name = name;
            _roles = new HashSet<string>(roles, StringComparer.OrdinalIgnoreCase);
            SecurityStamp = securityStamp ?? string.Empty;
        }

        public string Name { get; }

        public string SecurityStamp { get; }

        public bool IsInRole(string role)
        {
            return _roles.Contains(role);
        }

        public IReadOnlyList<string> Roles => _roles.ToList();
    }
}
