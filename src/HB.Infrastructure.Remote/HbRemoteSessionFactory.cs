using System.Net;
using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Remote
{
    public sealed class HbRemoteSessionFactory : IHbSessionFactory
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly bool _ownsClient;
        private readonly HbTokenProvider _tokens;
        private string? _userName;
        private LoginResponse? _login;
        private ICurrencyProviderCatalog? _currencyCatalog;
        private ICurrencySettingsService? _currencySettings;

        public HbRemoteSessionFactory(string baseUrl)
            : this(new HttpClient { BaseAddress = new Uri(baseUrl) }, true)
        {
        }

        public HbRemoteSessionFactory(HttpClient http)
            : this(http, false)
        {
        }

        private HbRemoteSessionFactory(HttpClient http, bool ownsClient)
        {
            _http = http;
            _ownsClient = ownsClient;
            _tokens = new HbTokenProvider(http);
        }

        public IHbSession Open(string userName, string password, string tablespace)
        {
            if (_tokens.AccessToken is null)
            {
                Login(userName, password);
            }

            return new HbRemoteSession(_http, _tokens, tablespace);
        }

        public IHbSession OpenTrusted(string userName, string tablespace)
        {
            throw new NotSupportedException("OpenTrusted is not available over HTTP.");
        }

        public LoginInfo Login(string userName, string password)
        {
            _login = PostLogin(userName, password);
            _tokens.SetTokens(_login.Token, _login.RefreshToken);
            _userName = userName;
            return new LoginInfo
            {
                UserName = userName,
                Roles = _login.Roles,
                Tablespaces = _login.Tablespaces
            };
        }

        public object GetSystemService(Type serviceType)
        {
            if (serviceType == typeof(IHbAdminService))
            {
                if (_tokens.AccessToken is null)
                {
                    throw new InvalidOperationException("Not logged in.");
                }

                return new RemoteAdminService(_http, _tokens);
            }

            if (serviceType == typeof(IAuthenticationService))
            {
                if (_tokens.AccessToken is null || _userName is null)
                {
                    throw new InvalidOperationException("Not logged in.");
                }

                return new RemoteAuthenticationService(_http, _tokens, _userName);
            }

            if (serviceType == typeof(ICurrencyProviderCatalog))
            {
                if (_tokens.AccessToken is null)
                {
                    throw new InvalidOperationException("Not logged in.");
                }

                return _currencyCatalog ??= new RemoteCurrencyProviderCatalog(_http, _tokens);
            }

            if (serviceType == typeof(ICurrencySettingsService))
            {
                if (_tokens.AccessToken is null)
                {
                    throw new InvalidOperationException("Not logged in.");
                }

                return _currencySettings ??= new RemoteCurrencySettingsService(_http, _tokens);
            }

            throw new NotSupportedException("Service " + serviceType.FullName + " is not available over HTTP.");
        }

        public void Dispose()
        {
            if (_ownsClient)
            {
                _http.Dispose();
            }
        }

        private LoginResponse PostLogin(string userName, string password)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { user = userName, password }, Json),
                    Encoding.UTF8,
                    "application/json")
            };
            RemoteHttp.ApplyLanguage(request);
            using var response = _http.Send(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.InvalidCredentials));
            }

            response.EnsureSuccessStatusCode();
            using var stream = response.Content.ReadAsStream();
            return JsonSerializer.Deserialize<LoginResponse>(stream, Json)
                ?? throw new InvalidOperationException("Empty login response.");
        }
    }

    public sealed class HbRemoteSession : IHbSession
    {
        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;
        private readonly string _tablespace;

        public HbRemoteSession(HttpClient http, HbTokenProvider tokens, string tablespace)
        {
            _http = http;
            _tokens = tokens;
            _tablespace = tablespace;
        }

        public object GetService(Type serviceType)
        {
            if (serviceType == typeof(IAccountsService))
            {
                return new RemoteAccountsService(_http, _tokens, _tablespace);
            }

            if (serviceType == typeof(ITransactionsService))
            {
                return new RemoteTransactionsService(_http, _tokens, _tablespace);
            }

            if (serviceType == typeof(IHbReportProvider))
            {
                return new RemoteReportProvider(_http, _tokens, _tablespace);
            }

            if (serviceType == typeof(IHbOlapReportProvider))
            {
                return new RemoteOlapReportProvider(_http, _tokens, _tablespace);
            }

            if (serviceType == typeof(ICurrencyBalanceService))
            {
                return new RemoteCurrencyBalanceService(_http, _tokens, _tablespace);
            }

            if (serviceType == typeof(IBaseCurrencyService))
            {
                return new RemoteBaseCurrencyService(_http, _tokens, _tablespace);
            }

            throw new NotSupportedException("Service " + serviceType.FullName + " is not available over HTTP.");
        }

        public void Dispose()
        {
        }
    }

    public sealed class LoginResponse
    {
        public string Token { get; set; } = string.Empty;

        public string RefreshToken { get; set; } = string.Empty;

        public string[] Roles { get; set; } = Array.Empty<string>();

        public string[] Tablespaces { get; set; } = Array.Empty<string>();
    }
}
