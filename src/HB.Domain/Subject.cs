namespace HB.Domain
{
    public sealed class Subject
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public SubjectType Type { get; set; }

        public string? Description { get; set; }

        public string? PasswordHash { get; set; }
    }
}
