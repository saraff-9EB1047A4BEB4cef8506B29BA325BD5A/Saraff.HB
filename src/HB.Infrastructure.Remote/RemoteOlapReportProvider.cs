using System.Globalization;
using HB.Contracts;

namespace HB.Infrastructure.Remote
{
    public sealed class RemoteOlapReportProvider : RemoteClientBase, IHbOlapReportProvider
    {
        public RemoteOlapReportProvider(HttpClient http, HbTokenProvider tokens, string tablespace)
            : base(http, tokens, tablespace)
        {
        }

        public IHbOlapReport[] GetOlapReports(HbOlapDetailLevel level, DateTime? startDate, DateTime? endDate)
        {
            var url = "/api/olap?level=" + (int)level;
            if (startDate.HasValue) url += "&start=" + startDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (endDate.HasValue) url += "&end=" + endDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var catalog = GetAsync<OlapResultDto[]>(url + "&catalog=true").GetAwaiter().GetResult();
            return catalog.Select(metadata =>
            {
                var reportUrl = url + "&code=" + Uri.EscapeDataString(metadata.Code);
                return (IHbOlapReport)new RemoteReport(metadata,
                    () => GetAsync<OlapResultDto>(reportUrl).GetAwaiter().GetResult().Rows,
                    () => GetAsync<OlapExportDto>(reportUrl + "&export=true").GetAwaiter().GetResult());
            }).ToArray();
        }

        public void Dispose() { }

        private sealed class RemoteReport(OlapResultDto metadata, Func<List<OlapRowDto>> loadRows,
            Func<OlapExportDto> loadExport) : IHbOlapReport
        {
            private List<OlapRowDto>? _rows;
            private OlapExportDto? _export;

            public string Code => metadata.Code;
            public string DimensionName => metadata.DimensionName;
            public HbOlapDetailLevel DetailLevel => metadata.DetailLevel;
            public string[] RowFields => metadata.RowFields;
            public string[] ColumnFields => metadata.ColumnFields;
            public string[] PageFields => metadata.PageFields;
            public string DataField => metadata.DataField;
            public HbOlapConsolidationFunction ConsolidationFunction => metadata.ConsolidationFunction;
            public IReadOnlyList<OlapRowDto> GetData() => _rows ??= loadRows();
            public OlapExportDto GetExportData() => _export ??= loadExport();
            public void Dispose() { }
        }
    }
}
