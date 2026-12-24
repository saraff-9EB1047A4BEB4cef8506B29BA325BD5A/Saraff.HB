namespace HB.Contracts
{
    public sealed class CurrencySettings
    {
        public List<string> DisabledProviders { get; set; } = new();

        public Dictionary<string, List<string>> DisabledCurrenciesByProvider { get; set; } = new();
    }
}
