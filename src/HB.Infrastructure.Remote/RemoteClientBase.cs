using System.Text;
using System.Text.Json;

namespace HB.Infrastructure.Remote
{
    public abstract class RemoteClientBase
    {
        protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        protected readonly HttpClient Http;
        protected HbTokenProvider Tokens { get; }
        protected string Tablespace { get; }

        protected RemoteClientBase(HttpClient http, HbTokenProvider tokens, string tablespace)
        {
            Http = http;
            Tokens = tokens;
            Tablespace = tablespace;
        }

        protected Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null)
        {
            return RemoteHttp.SendAsync(Http, Tokens, () =>
            {
                var request = new HttpRequestMessage(method, url);
                if (body is not null)
                {
                    request.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
                }

                request.Headers.Add("X-Hb-Tablespace", Tablespace);
                return request;
            });
        }

        protected async Task<T> GetAsync<T>(string url)
        {
            using var response = await SendAsync(HttpMethod.Get, url).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        protected async Task<T> PostAsync<T>(string url, object body)
        {
            using var response = await SendAsync(HttpMethod.Post, url, body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        protected async Task PostAsync(string url, object body)
        {
            using var response = await SendAsync(HttpMethod.Post, url, body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        protected async Task<T> PutAsync<T>(string url, object body)
        {
            using var response = await SendAsync(HttpMethod.Put, url, body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, Json).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Empty response.");
        }

        protected async Task PutAsync(string url, object body)
        {
            using var response = await SendAsync(HttpMethod.Put, url, body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        protected async Task DeleteAsync(string url)
        {
            using var response = await SendAsync(HttpMethod.Delete, url).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
    }
}
