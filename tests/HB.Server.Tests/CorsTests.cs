using System.Net;
using System.Net.Http;
using HB.Server;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace HB.Server.Tests
{
    public sealed class CorsTests
    {
        private const string JwtKey = "HbTests-Signing-Key-0123456789-0123456789-ABCDEF";
        private const string AllowedOrigin = "http://localhost:8080";

        private static async Task<(WebApplication App, HttpClient Client)> StartAsync(params string[] extraArgs)
        {
            var args = new[] { "Jwt:Key=" + JwtKey }.Concat(extraArgs).ToArray();
            var app = Program.BuildApp(args);
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartAsync();
            var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
            return (app, client);
        }

        private static async Task StopAsync(WebApplication app, HttpClient client)
        {
            client.Dispose();
            await app.StopAsync();
            ((IDisposable)app).Dispose();
        }

        [Fact]
        public async Task Preflight_AllowedOrigin_AllowsApiHeaders()
        {
            var (app, client) = await StartAsync("Cors:AllowedOrigins:0=" + AllowedOrigin);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Options, "/api/accounts");
                request.Headers.Add("Origin", AllowedOrigin);
                request.Headers.Add("Access-Control-Request-Method", "GET");
                request.Headers.Add(
                    "Access-Control-Request-Headers",
                    "authorization,x-hb-tablespace,accept-language");

                using var response = await client.SendAsync(request);

                Assert.True(response.IsSuccessStatusCode, $"Unexpected status {(int)response.StatusCode}");
                Assert.Equal(
                    AllowedOrigin,
                    Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));

                var allowHeaders = string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers"))
                    .ToLowerInvariant();
                Assert.Contains("authorization", allowHeaders);
                Assert.Contains("x-hb-tablespace", allowHeaders);
                Assert.Contains("accept-language", allowHeaders);
                Assert.Contains(
                    response.Headers,
                    header => string.Equals(header.Key, "Access-Control-Max-Age", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                await StopAsync(app, client);
            }
        }

        [Fact]
        public async Task ActualRequest_AllowedOrigin_ReturnsCorsHeader()
        {
            var (app, client) = await StartAsync("Cors:AllowedOrigins:0=" + AllowedOrigin);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                request.Headers.Add("Origin", AllowedOrigin);

                using var response = await client.SendAsync(request);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(
                    AllowedOrigin,
                    Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
            }
            finally
            {
                await StopAsync(app, client);
            }
        }

        [Fact]
        public async Task DisallowedOrigin_DoesNotReceiveCorsHeader()
        {
            var (app, client) = await StartAsync("Cors:AllowedOrigins:0=" + AllowedOrigin);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                request.Headers.Add("Origin", "http://evil.example");

                using var response = await client.SendAsync(request);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            }
            finally
            {
                await StopAsync(app, client);
            }
        }

        [Fact]
        public async Task EmptyAllowedOrigins_DisablesCors()
        {
            var (app, client) = await StartAsync();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                request.Headers.Add("Origin", AllowedOrigin);

                using var response = await client.SendAsync(request);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            }
            finally
            {
                await StopAsync(app, client);
            }
        }

        [Fact]
        public async Task AllowAnyOrigin_AllowsExternalOriginAndApiHeaders()
        {
            var (app, client) = await StartAsync("Cors:AllowAnyOrigin=true");
            try
            {
                using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/accounts");
                preflight.Headers.Add("Origin", "http://192.168.1.50:8080");
                preflight.Headers.Add("Access-Control-Request-Method", "GET");
                preflight.Headers.Add(
                    "Access-Control-Request-Headers",
                    "authorization,x-hb-tablespace,accept-language");

                using var preflightResponse = await client.SendAsync(preflight);

                Assert.True(preflightResponse.IsSuccessStatusCode, $"Unexpected status {(int)preflightResponse.StatusCode}");
                var allowOrigin = Assert.Single(preflightResponse.Headers.GetValues("Access-Control-Allow-Origin"));
                Assert.True(allowOrigin == "*" || allowOrigin == "http://192.168.1.50:8080");
                var allowHeaders = string.Join(",", preflightResponse.Headers.GetValues("Access-Control-Allow-Headers"))
                    .ToLowerInvariant();
                Assert.Contains("authorization", allowHeaders);
                Assert.Contains("x-hb-tablespace", allowHeaders);

                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
                request.Headers.Add("Origin", "http://external-host.example:8080");
                using var response = await client.SendAsync(request);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var actualAllowOrigin = Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin"));
                Assert.True(actualAllowOrigin == "*" || actualAllowOrigin == "http://external-host.example:8080");
            }
            finally
            {
                await StopAsync(app, client);
            }
        }

        [Theory]
        [InlineData("*")]
        [InlineData("https://example.com/path")]
        [InlineData("ftp://example.com")]
        [InlineData("not-an-origin")]
        public void InvalidOrigin_FailsFast(string origin)
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                Program.BuildApp(new[] { "Jwt:Key=" + JwtKey, "Cors:AllowedOrigins:0=" + origin }));
            Assert.Contains("Cors:AllowedOrigins", ex.Message);
        }
    }
}
