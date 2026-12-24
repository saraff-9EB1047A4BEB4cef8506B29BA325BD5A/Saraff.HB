using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Contracts;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteCurrencyProviderCatalog : ICurrencyProviderCatalog
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;
        private readonly Lazy<IReadOnlyList<ICurrencyRatesProvider>> _providers;

        public RemoteCurrencyProviderCatalog(HttpClient http, HbTokenProvider tokens)
        {
            _http = http;
            _tokens = tokens;
            _providers = new Lazy<IReadOnlyList<ICurrencyRatesProvider>>(LoadProviders);
        }

        public IReadOnlyList<ICurrencyRatesProvider> Providers => _providers.Value;

        private IReadOnlyList<ICurrencyRatesProvider> LoadProviders()
        {
            using var response = SendAsync(HttpMethod.Get, "/api/currency/providers").GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(ReadErrorAsync(response).GetAwaiter().GetResult());
            }

            using var stream = response.Content.ReadAsStream();
            var providers = JsonSerializer.Deserialize<List<CurrencyProviderDto>>(stream, Json) ?? new List<CurrencyProviderDto>();
            return providers
                .Where(p => !string.IsNullOrWhiteSpace(p.Name))
                .Select(p => (ICurrencyRatesProvider)new RemoteCurrencyRatesProvider(_http, _tokens, p.Name!))
                .ToList();
        }

        private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null)
        {
            return RemoteHttp.SendAsync(_http, _tokens, () =>
            {
                var request = new HttpRequestMessage(method, url);
                if (body is not null)
                {
                    request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
                }

                return request;
            });
        }

        private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
        {
            try
            {
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var error = JsonSerializer.Deserialize<ErrorResponse>(text, Json);
                    if (!string.IsNullOrWhiteSpace(error?.Error))
                    {
                        return error!.Error!;
                    }
                }
            }
            catch
            {
            }

            return "HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase;
        }

        private sealed class CurrencyProviderDto
        {
            public string? Name { get; set; }
        }

        private sealed class ErrorResponse
        {
            public string? Error { get; set; }
        }
    }

    public sealed class RemoteCurrencyRatesProvider : ICurrencyRatesProvider
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;
        private readonly string _name;

        public RemoteCurrencyRatesProvider(HttpClient http, HbTokenProvider tokens, string name)
        {
            _http = http;
            _tokens = tokens;
            _name = name;
        }

        public string Name => _name;

        public async Task<IReadOnlyList<CurrencyEntity>> GetCurrenciesAsync()
        {
            return await GetAsync<List<CurrencyEntity>>("/api/currency/providers/" + Uri.EscapeDataString(_name) + "/currencies").ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<CurrencyRate>> GetRatesAsync(DateTime date)
        {
            var url = "/api/currency/providers/" + Uri.EscapeDataString(_name) + "/rates?date="
                + Uri.EscapeDataString(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            return await GetAsync<List<CurrencyRate>>(url).ConfigureAwait(false);
        }

        private async Task<T> GetAsync<T>(string url)
        {
            using var response = await RemoteHttp.SendAsync(_http, _tokens, () => new HttpRequestMessage(HttpMethod.Get, url)).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(await ReadErrorAsync(response).ConfigureAwait(false));
            }

            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
        {
            try
            {
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    using var document = JsonDocument.Parse(text);
                    if (document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                    {
                        return error.GetString() ?? "HTTP " + (int)response.StatusCode;
                    }
                }
            }
            catch
            {
            }

            return "HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase;
        }
    }

    public sealed class RemoteCurrencySettingsService : ICurrencySettingsService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;

        public RemoteCurrencySettingsService(HttpClient http, HbTokenProvider tokens)
        {
            _http = http;
            _tokens = tokens;
        }

        public CurrencySettings Load()
        {
            using var response = SendAsync(HttpMethod.Get, "/api/currency/settings", null).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            using var stream = response.Content.ReadAsStream();
            return JsonSerializer.Deserialize<CurrencySettings>(stream, Json) ?? new CurrencySettings();
        }

        public void Save(CurrencySettings settings)
        {
            using var response = SendAsync(HttpMethod.Put, "/api/currency/settings", settings).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
        }

        private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body)
        {
            return RemoteHttp.SendAsync(_http, _tokens, () =>
            {
                var request = new HttpRequestMessage(method, url);
                if (body is not null)
                {
                    request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
                }

                return request;
            });
        }
    }
}
