namespace HB.Contracts
{
    public sealed class CurrencyBalance
    {
        public string Currency { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }
}
