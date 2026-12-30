using System.Net;
using System.Net.Http;
using System.Text;
using HB.Infrastructure.Remote;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;

namespace HB.Server.Tests;

public class RemoteReportProviderTests
{
    [Fact]
    public void SendsCalendarDatesWithoutTimeZoneOffset()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var tokens = new HbTokenProvider(http);
        tokens.SetTokens("test", null);
        using var provider = new RemoteReportProvider(http, tokens, "books");
        using var reporter = provider.GetReporter(
            new DateTime(2026, 12, 30, 0, 0, 0, DateTimeKind.Local),
            new DateTime(2026, 12, 30, 23, 45, 0, DateTimeKind.Local));

        Assert.Empty(reporter.GetReportNodes(null));

        Assert.Equal("/api/report", handler.Path);
        var args = QueryHelpers.ParseQuery(handler.Query);
        Assert.Equal("2026-12-30", args["start"].ToString());
        Assert.Equal("2026-12-30", args["end"].ToString());
        Assert.Equal("books", Assert.Single(handler.Tablespace));
        Assert.Equal("Bearer test", handler.Authorization);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public string? Query { get; private set; }
        public string? Authorization { get; private set; }
        public IReadOnlyList<string> Tablespace { get; private set; } = Array.Empty<string>();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            Query = request.RequestUri.Query;
            Authorization = request.Headers.Authorization?.ToString();
            Tablespace = request.Headers.TryGetValues("X-Hb-Tablespace", out var values) ? values.ToList() : Array.Empty<string>();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            });
        }
    }
}
