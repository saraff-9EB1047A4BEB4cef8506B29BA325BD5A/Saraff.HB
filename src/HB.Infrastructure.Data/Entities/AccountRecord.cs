using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("Accounts")]
    public sealed class AccountRecord
    {
        [PrimaryKey, Identity]
        public int Id { get; set; }

        [Column, NotNull]
        public string Code { get; set; } = string.Empty;

        [Column, NotNull]
        public string Name { get; set; } = string.Empty;

        [Column, Nullable]
        public string? Description { get; set; }

        [Column, NotNull]
        public byte Kind { get; set; }

        [Column, Nullable]
        public int? ParentAccountId { get; set; }

        [Column, NotNull]
        public byte Domain { get; set; }

        [Column, Nullable]
        public string? CurrencyCode { get; set; }
    }
}
