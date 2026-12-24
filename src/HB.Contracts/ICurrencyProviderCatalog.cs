namespace HB.Contracts
{
    public interface ICurrencyProviderCatalog
    {
        IReadOnlyList<ICurrencyRatesProvider> Providers { get; }
    }
}
