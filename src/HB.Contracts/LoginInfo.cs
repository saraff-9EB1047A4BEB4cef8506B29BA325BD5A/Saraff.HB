namespace HB.Contracts
{
    public sealed class LoginInfo
    {
        public string UserName { get; set; } = string.Empty;

        public string SecurityStamp { get; set; } = string.Empty;

        public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();

        public IReadOnlyList<string> Tablespaces { get; set; } = Array.Empty<string>();
    }
}
