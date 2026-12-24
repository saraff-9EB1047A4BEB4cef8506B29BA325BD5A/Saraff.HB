using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("Acl")]
    public sealed class AclRecord
    {
        [PrimaryKey, Identity]
        public int Id { get; set; }

        [Column, NotNull]
        public int SubjectId { get; set; }

        [Column, NotNull]
        public int ObjectId { get; set; }

        [Column, NotNull]
        public int Permissions { get; set; }
    }
}
