namespace HB.Contracts
{
    public sealed class CurrencyEntity
    {
        public string Id { get; set; } = string.Empty;

        public string Code { get; set; } = string.Empty;

        public string Abbreviation { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public int Scale { get; set; } = 1;
    }
}
