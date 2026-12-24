namespace HB.Domain
{
    public sealed class Transaction
    {
        public long Id { get; set; }

        public DateTime Date { get; set; }

        public int DebitAccountId { get; set; }

        public int CreditAccountId { get; set; }

        public decimal Amount { get; set; }

        public decimal Quantity { get; set; }

        public string Comment { get; set; } = string.Empty;

        public OperationKind OperationKind { get; set; }

        public string? CounterpartyName { get; set; }

        // For purchases, conversions and denominations Amount is the debited amount; for sales it is the proceeds.
        public (decimal Debit, decimal Credit) GetAccountAmounts() => OperationKind switch
        {
            OperationKind.Purchase or OperationKind.Conversion or OperationKind.Denomination => (Amount, Quantity),
            OperationKind.Sale => (Quantity, Amount),
            // For interest the debit account identifies the currency, not a transfer from cash.
            OperationKind.DepositInterest => (0m, Amount),
            _ => (Amount, Amount)
        };

        public static void Validate(Transaction transaction)
        {
            ArgumentNullException.ThrowIfNull(transaction);

            if (transaction.Amount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(transaction), "Transaction amount must be greater than zero.");
            }

            if (transaction.DebitAccountId == transaction.CreditAccountId)
            {
                throw new ArgumentException("Debit and credit accounts must differ.", nameof(transaction));
            }
        }
    }
}
