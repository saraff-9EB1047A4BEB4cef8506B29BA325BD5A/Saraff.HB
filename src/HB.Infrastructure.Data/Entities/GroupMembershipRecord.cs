using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("GroupMemberships")]
    public sealed class GroupMembershipRecord
    {
        [PrimaryKey, Identity]
        public int Id { get; set; }

        [Column, NotNull]
        public int GroupId { get; set; }

        [Column, NotNull]
        public int SubjectId { get; set; }
    }
}
