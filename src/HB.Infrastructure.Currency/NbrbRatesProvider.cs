using System.Globalization;
using System.Text.Json;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Currency
{
    public sealed class NbrbRatesProvider : ICurrencyRatesProvider
    {
        private static readonly HttpClient Http = new();
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        public string Name => HbText.Get(HbKeys.Currency.Provider.Nbrb);

        public async Task<IReadOnlyList<CurrencyEntity>> GetCurrenciesAsync()
        {
            var currencies = await GetJsonAsync<List<NbrbCurrency>>("https://api.nbrb.by/exrates/currencies").ConfigureAwait(false);
            var today = DateTime.Today;
            return currencies
                .Where(c => IsActive(c.Cur_DateEnd, today))
                .GroupBy(c => c.Cur_Abbreviation, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(c => ParseDate(c.Cur_DateStart)).First())
                .Select(c => new CurrencyEntity
                {
                    Id = c.Cur_ID.ToString(),
                    Code = c.Cur_Code,
                    Abbreviation = c.Cur_Abbreviation,
                    Name = c.Cur_Name,
                    Scale = c.Cur_Scale
                })
                .ToList();
        }

        public async Task<IReadOnlyList<CurrencyRate>> GetRatesAsync(DateTime date)
        {
            var url = "https://api.nbrb.by/exrates/rates?periodicity=0&ondate=" + date.ToString("yyyy-M-d", CultureInfo.InvariantCulture);
            var rates = await GetJsonAsync<List<NbrbRate>>(url).ConfigureAwait(false);
            return rates
                .Select(r => new CurrencyRate
                {
                    CurrencyId = r.Cur_ID.ToString(),
                    Abbreviation = r.Cur_Abbreviation,
                    Scale = r.Cur_Scale,
                    Rate = r.Cur_OfficialRate,
                    Date = date
                })
                .ToList();
        }

        private static async Task<T> GetJsonAsync<T>(string url)
        {
            using var stream = await Http.GetStreamAsync(url).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        private static bool IsActive(string? dateEnd, DateTime today)
        {
            if (string.IsNullOrEmpty(dateEnd))
            {
                return true;
            }

            return DateTime.TryParse(dateEnd, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) && end >= today;
        }

        private static DateTime ParseDate(string? value)
        {
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : DateTime.MinValue;
        }

        private sealed class NbrbCurrency
        {
            public int Cur_ID { get; set; }
            public string Cur_Code { get; set; } = string.Empty;
            public string Cur_Abbreviation { get; set; } = string.Empty;
            public string Cur_Name { get; set; } = string.Empty;
            public int Cur_Scale { get; set; } = 1;
            public string? Cur_DateStart { get; set; }
            public string? Cur_DateEnd { get; set; }
        }

        private sealed class NbrbRate
        {
            public int Cur_ID { get; set; }
            public string Cur_Abbreviation { get; set; } = string.Empty;
            public int Cur_Scale { get; set; } = 1;
            public decimal Cur_OfficialRate { get; set; }
        }
    }
}
