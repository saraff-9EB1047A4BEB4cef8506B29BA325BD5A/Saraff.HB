using System.Text;
using System.Text.Json;
using HB.Application;
using HB.Contracts;
using HB.Localization;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteAuthenticationService : IAuthenticationService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly HbTokenProvider _tokens;
        private readonly string _userName;

        public RemoteAuthenticationService(HttpClient http, HbTokenProvider tokens, string userName)
        {
            _http = http;
            _tokens = tokens;
            _userName = userName;
        }

        public Task<IHbPrincipal> AuthenticateAsync(string userName, string password)
        {
            throw new NotSupportedException("Use IHbSessionFactory.Login for HTTP authentication.");
        }

        public Task<IHbPrincipal> ResolveAsync(string userName)
        {
            throw new NotSupportedException("Authentication is resolved by the HTTP server from the JWT.");
        }

        public async Task ChangePasswordAsync(string userName, string currentPassword, string newPassword)
        {
            if (!string.Equals(userName, _userName, StringComparison.OrdinalIgnoreCase))
            {
                throw new HbException(HbText.Get(HbKeys.Errors.Auth.ChangeOwnOnly));
            }

            using var response = await RemoteHttp.SendAsync(_http, _tokens, () =>
                new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new { currentPassword, newPassword }, Json),
                        Encoding.UTF8,
                        "application/json")
                }).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new HbException(await ReadErrorAsync(response).ConfigureAwait(false));
            }

            await UpdateTokensAsync(response).ConfigureAwait(false);
        }

        private async Task UpdateTokensAsync(HttpResponseMessage response)
        {
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                var updated = await JsonSerializer.DeserializeAsync<TokenResponse>(stream, Json).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(updated?.Token))
                {
                    _tokens.SetTokens(updated.Token, string.IsNullOrEmpty(updated.RefreshToken) ? _tokens.RefreshToken : updated.RefreshToken);
                }
            }
            catch (JsonException)
            {
            }
        }

        private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
        {
            var fallback = HbText.Get(HbKeys.Errors.Auth.ChangePasswordFailed);
            try
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(body))
                {
                    return fallback;
                }

                using var document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("error", out var error)
                    && error.ValueKind == JsonValueKind.String)
                {
                    var text = error.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        return text!;
                    }
                }
            }
            catch (JsonException)
            {
            }

            return fallback;
        }

        private sealed class TokenResponse
        {
            public string? Token { get; set; }

            public string? RefreshToken { get; set; }
        }
    }
}
