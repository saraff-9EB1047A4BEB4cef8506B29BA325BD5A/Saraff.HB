using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Contracts;
using HB.Infrastructure.Remote;
using Xunit;

namespace HB.Server.Tests
{
    public sealed class RemoteCurrencyServiceTests
    {
        [Fact]
        public async Task RemoteCurrencyCatalog_RoutesProviderCallsToServer()
        {
            var handler = new CurrencyApiHandler();
            using var http = new HttpClient(handler)
            {
                BaseAddress = new Uri("http://localhost")
            };
            var tokens = new HbTokenProvider(http);
            tokens.SetTokens("access", "refresh");

            ICurrencyProviderCatalog catalog = new RemoteCurrencyProviderCatalog(http, tokens);
            Assert.Equal(2, catalog.Providers.Count);
            Assert.Equal(new[] { "ЦБ РФ", "НБ РБ" }, catalog.Providers.Select(p => p.Name).ToArray());

            var provider = catalog.Providers[0];
            var currencies = await provider.GetCurrenciesAsync();
            var currency = Assert.Single(currencies);
            Assert.Equal("USD", currency.Abbreviation);
            Assert.Equal(1, currency.Scale);

            var rates = await provider.GetRatesAsync(new DateTime(2026, 12, 24));
            var rate = Assert.Single(rates);
            Assert.Equal("USD", rate.Abbreviation);
            Assert.Equal(84.1975m, rate.Rate);

            Assert.Contains(handler.Requests, r => r.Method == HttpMethod.Get
                && Uri.UnescapeDataString(r.Uri!.AbsolutePath) == "/api/currency/providers/ЦБ РФ/currencies");
            Assert.Contains(handler.Requests, r => r.Method == HttpMethod.Get
                && r.Uri!.Query == "?date=2026-12-24");
            Assert.All(handler.Requests, r => Assert.Equal("Bearer", r.AuthorizationScheme));
            Assert.All(handler.Requests, r => Assert.Equal("access", r.AuthorizationParameter));
        }

        [Fact]
        public void RemoteCurrencySettingsService_RoundTrips()
        {
            var handler = new CurrencyApiHandler();
            using var http = new HttpClient(handler)
            {
                BaseAddress = new Uri("http://localhost")
            };
            var tokens = new HbTokenProvider(http);
            tokens.SetTokens("access", "refresh");

            ICurrencySettingsService settings = new RemoteCurrencySettingsService(http, tokens);
            var loaded = settings.Load();
            Assert.Equal(new[] { "НБ РБ" }, loaded.DisabledProviders.ToArray());
            Assert.Equal(new[] { "USD" }, loaded.DisabledCurrenciesByProvider["ЦБ РФ"].ToArray());

            var updated = new CurrencySettings();
            updated.DisabledProviders.Add("ЦБ РФ");
            updated.DisabledCurrenciesByProvider["ЦБ РФ"] = new List<string> { "EUR" };
            settings.Save(updated);

            var put = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Put);
            Assert.Equal("/api/currency/settings", put.Uri!.AbsolutePath);
            var saved = JsonSerializer.Deserialize<CurrencySettings>(put.Body!, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(saved);
            Assert.Equal(new[] { "ЦБ РФ" }, saved!.DisabledProviders.ToArray());
            Assert.Equal(new[] { "EUR" }, saved.DisabledCurrenciesByProvider["ЦБ РФ"].ToArray());
        }

        [Fact]
        public void CurrencyQueries_DoNotDeadlock_OnSynchronizationContextBoundThread()
        {
            var handler = new CurrencyApiHandler();
            using var http = new HttpClient(handler)
            {
                BaseAddress = new Uri("http://localhost")
            };
            var tokens = new HbTokenProvider(http);
            tokens.SetTokens("access", "refresh");
            ICurrencyProviderCatalog catalog = new RemoteCurrencyProviderCatalog(http, tokens);
            ICurrencySettingsService settings = new RemoteCurrencySettingsService(http, tokens);

            Exception? failure = null;
            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext());
                try
                {
                    foreach (var provider in catalog.Providers)
                    {
                        provider.GetCurrenciesAsync().GetAwaiter().GetResult();
                        provider.GetRatesAsync(new DateTime(2026, 12, 24)).GetAwaiter().GetResult();
                    }

                    settings.Load();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            })
            {
                IsBackground = true
            };

            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "Remote currency queries deadlocked on the calling synchronization context.");
            Assert.Null(failure);
        }

        private sealed class NonPumpingSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state)
            {
            }
        }

        private sealed class CurrencyApiHandler : HttpMessageHandler
        {
            public List<CapturedRequest> Requests { get; } = new();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string? body = null;
                if (request.Content is not null)
                {
                    body = await request.Content.ReadAsStringAsync(cancellationToken);
                }

                var uri = request.RequestUri!;
                Requests.Add(new CapturedRequest(
                    request.Method,
                    uri,
                    request.Headers.Authorization?.Scheme,
                    request.Headers.Authorization?.Parameter,
                    body));

                var path = Uri.UnescapeDataString(uri.AbsolutePath);
                var segments = path.Split('/');
                string json;
                if (path == "/api/currency/providers")
                {
                    json = "[{\"name\":\"ЦБ РФ\"},{\"name\":\"НБ РБ\"}]";
                }
                else if (segments.Length == 6 && segments[1] == "api" && segments[2] == "currency"
                    && segments[3] == "providers" && segments[5] == "currencies")
                {
                    json = "[{\"id\":\"1\",\"code\":\"840\",\"abbreviation\":\"USD\",\"name\":\"Доллар США\",\"scale\":1}]";
                }
                else if (segments.Length == 6 && segments[1] == "api" && segments[2] == "currency"
                    && segments[3] == "providers" && segments[5] == "rates")
                {
                    json = "[{\"currencyId\":\"1\",\"abbreviation\":\"USD\",\"scale\":1,\"rate\":84.1975,\"date\":\"2026-12-24\"}]";
                }
                else if (path == "/api/currency/settings" && request.Method == HttpMethod.Get)
                {
                    json = "{\"disabledProviders\":[\"НБ РБ\"],\"disabledCurrenciesByProvider\":{\"ЦБ РФ\":[\"USD\"]}}";
                }
                else if (path == "/api/currency/settings" && request.Method == HttpMethod.Put)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK);
                }
                else
                {
                    return new HttpResponseMessage(HttpStatusCode.NotFound)
                    {
                        Content = new StringContent("{\"error\":\"not found\"}", Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }
        }

        private sealed record CapturedRequest(
            HttpMethod Method,
            Uri Uri,
            string? AuthorizationScheme,
            string? AuthorizationParameter,
            string? Body);
    }
}
