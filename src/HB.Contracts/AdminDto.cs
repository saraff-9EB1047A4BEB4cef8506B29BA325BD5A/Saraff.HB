namespace HB.Contracts
{
    public sealed class AdminSubjectDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    public sealed class AdminMembershipDto
    {
        public int Id { get; set; }

        public int GroupId { get; set; }

        public int SubjectId { get; set; }
    }

    public sealed class AdminTablespaceDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? ConnectionString { get; set; }
    }

    public sealed class AdminAclDto
    {
        public int Id { get; set; }

        public int SubjectId { get; set; }

        public int ObjectId { get; set; }

        public int Permissions { get; set; }
    }
}
