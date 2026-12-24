namespace HB.Domain
{
    public sealed class GroupMembership
    {
        public int Id { get; set; }

        public int GroupId { get; set; }

        public int SubjectId { get; set; }
    }
}
