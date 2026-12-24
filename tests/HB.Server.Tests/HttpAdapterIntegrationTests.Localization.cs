using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using HB.Application;
using HB.Bootstrap;
using HB.Contracts;
using HB.Infrastructure.Remote;
using Xunit;

namespace HB.Server.Tests
{
    public sealed partial class HttpAdapterIntegrationTests
    {
        private sealed class UiCultureScope : IDisposable
        {
            private readonly CultureInfo _saved = CultureInfo.CurrentUICulture;

            public UiCultureScope(string culture)
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            }

            public void Dispose()
            {
                CultureInfo.CurrentUICulture = _saved;
            }
        }

        private static async Task<HttpResponseMessage> SendWithLanguageAsync(
            HttpClient client, HttpMethod method, string url, string token, string? tablespace, string? language)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            if (tablespace is not null)
            {
                request.Headers.Add("X-Hb-Tablespace", tablespace);
            }

            if (language is not null)
            {
                request.Headers.AcceptLanguage.ParseAdd(language);
            }

            return await client.SendAsync(request);
        }

        [Fact]
        public async Task Server_LocalizesErrorsAndTablespaceHeaderByAcceptLanguage()
        {
            using var client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            var (token, _) = await LoginRawAsync(client, "admin", Password);

            async Task<string> LoginError(string? language)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
                {
                    Content = JsonContent.Create(new { user = "admin", password = "wrong-password" })
                };
                if (language is not null)
                {
                    request.Headers.AcceptLanguage.ParseAdd(language);
                }

                using var response = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.GetProperty("error").GetString()!;
            }

            Assert.Equal("Неверное имя пользователя или пароль.", await LoginError(null));
            Assert.Equal("Неверное имя пользователя или пароль.", await LoginError("ru-RU"));
            Assert.Equal("Invalid user name or password.", await LoginError("en-US"));
            Assert.Equal("Неверное имя пользователя или пароль.", await LoginError("de-DE"));

            async Task<string> HeaderError(string? language)
            {
                using var response = await SendWithLanguageAsync(client, HttpMethod.Get, "/api/accounts", token, null, language);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.GetProperty("error").GetString()!;
            }

            Assert.Equal("Не указано табличное пространство (X-Hb-Tablespace).", await HeaderError(null));
            Assert.Equal("Tablespace is not specified (X-Hb-Tablespace).", await HeaderError("en"));
        }

        [Fact]
        public async Task Server_LocalizesReportAndOlapByAcceptLanguageAndCodeIsStable()
        {
            using var client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            var (token, _) = await LoginRawAsync(client, "admin", Password);

            async Task<string[]> ReportNames(string language)
            {
                using var response = await SendWithLanguageAsync(client, HttpMethod.Get, "/api/report", token, Tablespace, language);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.EnumerateArray()
                    .Select(e => e.GetProperty("name").GetString()!)
                    .ToArray();
            }

            var ruNames = await ReportNames("ru");
            using (new UiCultureScope("en-US"))
            {
                var enNames = await ReportNames("en-US");
                Assert.Equal(new[] { "Expenses", "Income", "Currency", "Deposits", "Liabilities" }, enNames);
            }

            Assert.Equal(new[] { "Расходы", "Доходы", "Валюта", "Депозиты", "Обязательства" }, ruNames);

            async Task<JsonElement> OlapCatalog(string language)
            {
                using var response = await SendWithLanguageAsync(client, HttpMethod.Get,
                    "/api/olap?level=3&catalog=true", token, Tablespace, language);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.EnumerateArray()
                    .First(e => e.GetProperty("code").GetString() == "expenses").Clone();
            }

            var ruExpenses = await OlapCatalog("ru-RU");
            Assert.Equal("Расходы", ruExpenses.GetProperty("dimensionName").GetString());

            var enExpenses = await OlapCatalog("en-US");
            Assert.Equal("expenses", enExpenses.GetProperty("code").GetString());
            Assert.Equal("Expenses", enExpenses.GetProperty("dimensionName").GetString());

            async Task<JsonElement> OlapByCode(string language)
            {
                using var response = await SendWithLanguageAsync(client, HttpMethod.Get,
                    "/api/olap?level=3&code=expenses", token, Tablespace, language);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return document.RootElement.Clone();
            }

            var ruByCode = await OlapByCode("ru-RU");
            Assert.Equal("Расходы", ruByCode.GetProperty("dimensionName").GetString());
            var enByCode = await OlapByCode("en-US");
            Assert.Equal("Expenses", enByCode.GetProperty("dimensionName").GetString());

            using var oldNameResponse = await SendWithLanguageAsync(client, HttpMethod.Get,
                "/api/olap?level=3&name=" + Uri.EscapeDataString("Расходы"), token, Tablespace, "ru-RU");
            Assert.Equal(HttpStatusCode.OK, oldNameResponse.StatusCode);
        }

        [Fact]
        public async Task RemoteClient_SendsAcceptLanguageForErrors()
        {
            var baseUrl = _app.Urls.First();
            using var adminFactory = new HbRemoteSessionFactory(baseUrl);
            adminFactory.Login("admin", Password);
            var admin = (IHbAdminService)adminFactory.GetSystemService(typeof(IHbAdminService));
            var name = "http_loc_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var user = await admin.CreateUserAsync(name, "old-pass");
            try
            {
                using (new UiCultureScope("en-US"))
                {
                    using var badFactory = new HbRemoteSessionFactory(baseUrl);
                    var loginError = Assert.Throws<HbException>(() => badFactory.Login("admin", "wrong-password"));
                    Assert.Equal("Invalid user name or password.", loginError.Message);

                    using var userFactory = new HbRemoteSessionFactory(baseUrl);
                    userFactory.Login(name, "old-pass");
                    var auth = (IAuthenticationService)userFactory.GetSystemService(typeof(IAuthenticationService));
                    var error = await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(name, "wrong-pass", "new-pass"));
                    Assert.Equal("The current password is incorrect.", error.Message);
                }

                using (new UiCultureScope("ru-RU"))
                {
                    using var userFactory = new HbRemoteSessionFactory(baseUrl);
                    userFactory.Login(name, "old-pass");
                    var auth = (IAuthenticationService)userFactory.GetSystemService(typeof(IAuthenticationService));
                    var error = await Assert.ThrowsAsync<HbException>(() => auth.ChangePasswordAsync(name, "wrong-pass", "new-pass"));
                    Assert.Equal("Неверный текущий пароль.", error.Message);
                }
            }
            finally
            {
                await admin.RemoveSubjectAsync(user.Id);
            }
        }
    }
}
