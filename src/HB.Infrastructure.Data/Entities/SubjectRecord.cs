using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("Subjects")]
    public sealed class SubjectRecord
    {
        [PrimaryKey, Identity]
        public int Id { get; set; }

        [Column, NotNull]
        public string Name { get; set; } = string.Empty;

        [Column, NotNull]
        public byte Type { get; set; }

        [Column, Nullable]
        public string? Description { get; set; }

        [Column, Nullable]
        public string? PasswordHash { get; set; }
    }
}
