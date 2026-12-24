namespace HB.Contracts
{
    public sealed class CurrencyRate
    {
        public string CurrencyId { get; set; } = string.Empty;

        public string Abbreviation { get; set; } = string.Empty;

        public int Scale { get; set; } = 1;

        public decimal Rate { get; set; }

        public DateTime Date { get; set; }
    }
}
