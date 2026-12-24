namespace HB.Contracts
{
    public interface ICurrencyRatesProvider
    {
        string Name { get; }

        Task<IReadOnlyList<CurrencyEntity>> GetCurrenciesAsync();

        Task<IReadOnlyList<CurrencyRate>> GetRatesAsync(DateTime date);
    }
}
