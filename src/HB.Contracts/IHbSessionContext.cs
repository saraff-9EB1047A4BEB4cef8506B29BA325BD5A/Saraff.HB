namespace HB.Contracts
{
    public interface IHbPrincipal
    {
        string Name { get; }

        bool IsInRole(string role);

        IReadOnlyList<string> Roles { get; }

        string SecurityStamp { get; }
    }

    public interface IHbSessionContext
    {
        IHbPrincipal Principal { get; }

        string Tablespace { get; }
    }
}
