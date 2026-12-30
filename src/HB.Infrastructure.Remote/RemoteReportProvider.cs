using System.Globalization;
using HB.Contracts;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteReportProvider : RemoteClientBase, IHbReportProvider
    {
        public RemoteReportProvider(HttpClient http, HbTokenProvider tokens, string tablespace)
            : base(http, tokens, tablespace)
        {
        }

        public IHbReporter GetReporter(DateTime? startDate, DateTime? endDate)
        {
            return new RemoteReporter(Http, Tokens, Tablespace, startDate, endDate);
        }

        public void Dispose()
        {
        }
    }

    public sealed class RemoteReporter : RemoteClientBase, IHbReporter
    {
        private readonly DateTime? _start;
        private readonly DateTime? _end;

        public RemoteReporter(HttpClient http, HbTokenProvider tokens, string tablespace, DateTime? start, DateTime? end)
            : base(http, tokens, tablespace)
        {
            _start = start;
            _end = end;
        }

        public IReadOnlyList<ReportNodeDto> GetReportNodes(string? path)
        {
            return GetReportNodesAsync(path).GetAwaiter().GetResult();
        }

        public void Dispose()
        {
        }

        private async Task<IReadOnlyList<ReportNodeDto>> GetReportNodesAsync(string? path)
        {
            var query = new List<string>();
            if (!string.IsNullOrEmpty(path))
            {
                query.Add("path=" + Uri.EscapeDataString(path));
            }
            if (_start is DateTime start)
                query.Add("start=" + Uri.EscapeDataString(start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            if (_end is DateTime end)
                query.Add("end=" + Uri.EscapeDataString(end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

            var url = query.Count == 0 ? "/api/report" : "/api/report?" + string.Join("&", query);
            return await GetAsync<List<ReportNodeDto>>(url).ConfigureAwait(false);
        }
    }
}
