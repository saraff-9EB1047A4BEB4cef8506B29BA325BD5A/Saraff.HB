using System.ComponentModel;
using HB.Contracts;

namespace HB.Infrastructure.Currency
{
    public sealed class CurrencyProviderCatalog : Component, ICurrencyProviderCatalog
    {
        public IReadOnlyList<ICurrencyRatesProvider> Providers { get; } = new ICurrencyRatesProvider[]
        {
            new CbrRatesProvider(),
            new NbrbRatesProvider()
        };
    }
}
