namespace HB.Application
{
    public interface IBaseCurrencyService
    {
        Task<string?> GetActiveBaseCurrencyAsync();
    }
}
