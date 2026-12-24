using System.Globalization;
using System.Xml.Linq;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Currency
{
    public sealed class CbrRatesProvider : ICurrencyRatesProvider
    {
        private static readonly HttpClient Http = new();

        public string Name => HbText.Get(HbKeys.Currency.Provider.Cbr);

        public async Task<IReadOnlyList<CurrencyEntity>> GetCurrenciesAsync()
        {
            var valutes = await FetchAsync(DateTime.Today).ConfigureAwait(false);
            return valutes
                .Select(v => new CurrencyEntity
                {
                    Id = v.Id,
                    Code = v.NumCode,
                    Abbreviation = v.CharCode,
                    Name = v.Name,
                    Scale = v.Nominal
                })
                .ToList();
        }

        public async Task<IReadOnlyList<CurrencyRate>> GetRatesAsync(DateTime date)
        {
            var valutes = await FetchAsync(date).ConfigureAwait(false);
            return valutes
                .Select(v => new CurrencyRate
                {
                    CurrencyId = v.Id,
                    Abbreviation = v.CharCode,
                    Scale = v.Nominal,
                    Rate = v.Rate,
                    Date = date
                })
                .ToList();
        }

        private static async Task<List<CbrValute>> FetchAsync(DateTime date)
        {
            var url = "https://www.cbr.ru/scripts/XML_daily.asp?date_req=" + date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            using var stream = await Http.GetStreamAsync(url).ConfigureAwait(false);
            var document = XDocument.Load(stream);
            return document.Descendants("Valute")
                .Select(v => new CbrValute
                {
                    Id = (string?)v.Attribute("ID") ?? string.Empty,
                    NumCode = (string?)v.Element("NumCode") ?? string.Empty,
                    CharCode = (string?)v.Element("CharCode") ?? string.Empty,
                    Nominal = int.Parse((string?)v.Element("Nominal") ?? "1", CultureInfo.InvariantCulture),
                    Name = (string?)v.Element("Name") ?? string.Empty,
                    Rate = decimal.Parse(((string?)v.Element("Value") ?? "0").Replace(',', '.'), CultureInfo.InvariantCulture)
                })
                .ToList();
        }

        private sealed class CbrValute
        {
            public string Id { get; set; } = string.Empty;
            public string NumCode { get; set; } = string.Empty;
            public string CharCode { get; set; } = string.Empty;
            public int Nominal { get; set; } = 1;
            public string Name { get; set; } = string.Empty;
            public decimal Rate { get; set; }
        }
    }
}
