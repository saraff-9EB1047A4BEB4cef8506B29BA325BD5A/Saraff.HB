using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HB.Localization;

namespace HB.Infrastructure.Remote
{
    public sealed class HbTokenProvider
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly object _sync = new();
        private string? _accessToken;
        private string? _refreshToken;

        public HbTokenProvider(HttpClient http)
        {
            _http = http;
        }

        public string? AccessToken
        {
            get
            {
                lock (_sync)
                {
                    return _accessToken;
                }
            }
        }

        public string? RefreshToken
        {
            get
            {
                lock (_sync)
                {
                    return _refreshToken;
                }
            }
        }

        public void SetTokens(string? accessToken, string? refreshToken)
        {
            lock (_sync)
            {
                _accessToken = accessToken;
                _refreshToken = refreshToken;
            }
        }

        public async Task<string?> TryRefreshAsync(CancellationToken cancellationToken = default)
        {
            string? refresh;
            lock (_sync)
            {
                refresh = _refreshToken;
            }

            if (string.IsNullOrEmpty(refresh))
            {
                return null;
            }

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_sync)
                {
                    if (_refreshToken is null)
                    {
                        return null;
                    }

                    if (!string.Equals(_refreshToken, refresh, StringComparison.Ordinal))
                    {
                        return _accessToken;
                    }

                    refresh = _refreshToken;
                }

                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh")
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new { refreshToken = refresh }, Json),
                        Encoding.UTF8,
                        "application/json")
                };
                RemoteHttp.ApplyLanguage(request);

                using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    SetTokens(null, null);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                var tokens = await JsonSerializer.DeserializeAsync<RefreshResponse>(stream, Json, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(tokens?.Token))
                {
                    SetTokens(null, null);
                    return null;
                }

                lock (_sync)
                {
                    _accessToken = tokens.Token;
                    _refreshToken = string.IsNullOrEmpty(tokens.RefreshToken) ? refresh : tokens.RefreshToken;
                }

                return tokens.Token;
            }
            finally
            {
                _gate.Release();
            }
        }

        private sealed class RefreshResponse
        {
            public string? Token { get; set; }

            public string? RefreshToken { get; set; }
        }
    }

    internal static class RemoteHttp
    {
        public static async Task<HttpResponseMessage> SendAsync(
            HttpClient http,
            HbTokenProvider tokens,
            Func<HttpRequestMessage> createRequest)
        {
            var request = createRequest();
            ApplyLanguage(request);
            ApplyToken(request, tokens.AccessToken);
            var response = await http.SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
            {
                return response;
            }

            var refreshed = await tokens.TryRefreshAsync().ConfigureAwait(false);
            if (refreshed is null)
            {
                return response;
            }

            response.Dispose();
            request.Dispose();
            var retry = createRequest();
            ApplyLanguage(retry);
            ApplyToken(retry, refreshed);
            return await http.SendAsync(retry).ConfigureAwait(false);
        }

        public static void ApplyLanguage(HttpRequestMessage request)
        {
            request.Headers.AcceptLanguage.Clear();
            request.Headers.AcceptLanguage.ParseAdd(HbLocalization.TagForCurrent());
        }

        private static void ApplyToken(HttpRequestMessage request, string? token)
        {
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }
    }
}
