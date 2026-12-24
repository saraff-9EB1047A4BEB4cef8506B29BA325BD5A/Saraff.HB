using HB.Contracts;

namespace HB.Application
{
    public interface ICurrencyBalanceService
    {
        Task<IReadOnlyList<CurrencyBalance>> GetBalancesAsync(DateTime? asOf = null);
    }
}
