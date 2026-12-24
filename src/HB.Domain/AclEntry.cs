namespace HB.Domain
{
    public sealed class AclEntry
    {
        public int Id { get; set; }

        public int SubjectId { get; set; }

        public int ObjectId { get; set; }

        public int Permissions { get; set; }
    }
}
