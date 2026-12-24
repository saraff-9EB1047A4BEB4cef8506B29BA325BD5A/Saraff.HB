using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("Transactions")]
    public sealed class TransactionRecord
    {
        [PrimaryKey, Identity]
        public long Id { get; set; }

        [Column, NotNull]
        public DateTime Date { get; set; }

        [Column, NotNull]
        public int DebitAccountId { get; set; }

        [Column, NotNull]
        public int CreditAccountId { get; set; }

        [Column, NotNull]
        public decimal Amount { get; set; }

        [Column, NotNull]
        public decimal Quantity { get; set; }

        [Column, Nullable]
        public string? Comment { get; set; }

        [Column, NotNull]
        public byte OperationKind { get; set; }

        [Column, Nullable]
        public string? CounterpartyName { get; set; }
    }
}
