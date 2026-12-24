using HB.Contracts;

namespace HB.Application
{
    public interface ICurrencySettingsService
    {
        CurrencySettings Load();

        void Save(CurrencySettings settings);
    }
}
