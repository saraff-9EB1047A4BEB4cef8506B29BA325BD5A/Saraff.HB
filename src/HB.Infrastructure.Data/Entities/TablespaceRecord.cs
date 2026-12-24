using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("Tablespaces")]
    public sealed class TablespaceRecord
    {
        [PrimaryKey, Identity]
        public int Id { get; set; }

        [Column, NotNull]
        public string Name { get; set; } = string.Empty;

        [Column, Nullable]
        public string? ConnectionString { get; set; }
    }
}
