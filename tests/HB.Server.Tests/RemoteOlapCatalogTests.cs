using System.Net;
using System.Net.Http.Json;
using HB.Contracts;
using HB.Infrastructure.Remote;
using Microsoft.AspNetCore.WebUtilities;
using Xunit;

namespace HB.Server.Tests;

public class RemoteOlapCatalogTests
{
    [Fact]
    public void ReadsCatalogOnceAndFetchesOnlyTheSelectedReport()
    {
        var handler = new CatalogHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var tokens = new HbTokenProvider(http);
        tokens.SetTokens("test", null);
        using var provider = new RemoteOlapReportProvider(http, tokens, "books");
        var reports = provider.GetOlapReports(HbOlapDetailLevel.Quarter, new DateTime(2026, 1, 1), null);
        Assert.Equal(new[] { "Первый", CatalogHandler.Selected }, reports.Select(r => r.DimensionName));
        Assert.Equal(new[] { "first", "selected" }, reports.Select(r => r.Code));
        Assert.Equal(1, handler.Requests);
        var rows = reports[1].GetData();
        Assert.Equal(new[] { "RUB" }, Assert.Single(rows).ColumnHeaders);
        Assert.Same(rows, reports[1].GetData());
        Assert.Equal(2, handler.Requests);
        foreach (var report in reports) report.Dispose();
    }

    [Fact]
    public void SendsAcceptLanguageAndUsesStableCode()
    {
        var savedUi = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var handler = new CatalogHandler();
            using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
            var tokens = new HbTokenProvider(http);
            tokens.SetTokens("test", null);
            using var provider = new RemoteOlapReportProvider(http, tokens, "books");
            var reports = provider.GetOlapReports(HbOlapDetailLevel.Quarter, new DateTime(2026, 1, 1), null);
            var rows = reports[1].GetData();
            Assert.Equal(new[] { "RUB" }, Assert.Single(rows).ColumnHeaders);
            Assert.All(handler.Languages, lang => Assert.Equal("en", lang));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = savedUi;
        }
    }

    private sealed class CatalogHandler : HttpMessageHandler
    {
        internal const string Selected = "Отчёт & валюта";
        internal int Requests { get; private set; }
        internal List<string> Languages { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal("/api/olap", request.RequestUri!.AbsolutePath);
            Assert.Equal("books", Assert.Single(request.Headers.GetValues("X-Hb-Tablespace")));
            Assert.Equal("Bearer test", request.Headers.Authorization?.ToString());
            Languages.Add(string.Join(",", request.Headers.AcceptLanguage.Select(l => l.Value)));
            var args = QueryHelpers.ParseQuery(request.RequestUri.Query);
            Assert.Equal("2", args["level"].ToString());
            Assert.Equal("2026-01-01", args["start"].ToString());
            Assert.False(args.ContainsKey("end"));

            var result = new OlapResultDto { Code = "selected", DimensionName = Selected };
            HttpContent content;
            if (Requests == 1)
            {
                Assert.Equal("true", args["catalog"].ToString());
                content = JsonContent.Create(new[]
                {
                    new OlapResultDto { Code = "first", DimensionName = "Первый" },
                    result
                });
            }
            else
            {
                Assert.False(args.ContainsKey("name"));
                Assert.Equal("selected", args["code"].ToString());
                result.Rows.Add(new OlapRowDto { ColumnHeaders = new[] { "RUB" }, Value = 12m });
                content = JsonContent.Create(result);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
