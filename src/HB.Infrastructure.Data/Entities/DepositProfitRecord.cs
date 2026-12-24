using LinqToDB.Mapping;

namespace HB.Infrastructure.Data.Entities
{
    [Table("DepositProfits")]
    public sealed class DepositProfitRecord
    {
        [PrimaryKey, Identity]
        public long Id { get; set; }

        [Column, NotNull]
        public DateTime Date { get; set; }

        [Column, NotNull]
        public int DepositAccountId { get; set; }

        [Column, NotNull]
        public int CurrencyAccountId { get; set; }

        [Column, NotNull]
        public decimal Amount { get; set; }
    }
}
