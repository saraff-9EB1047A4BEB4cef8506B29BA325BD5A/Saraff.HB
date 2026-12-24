namespace HB.Domain
{
    public sealed class Tablespace
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? ConnectionString { get; set; }
    }
}
