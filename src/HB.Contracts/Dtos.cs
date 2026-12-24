using System;

namespace HB.Contracts
{
    public class ExpenseDto
    {
        public DateTime Date { get; set; }
        public string ExpensesType { get; set; } = string.Empty;
        public string ExpensesName { get; set; } = string.Empty;
        public decimal Value { get; set; }
        public string CurrencyName { get; set; } = string.Empty;
    }

    public class ProfitDto
    {
        public DateTime Date { get; set; }
        public string ProfitName { get; set; } = string.Empty;
        public decimal Value { get; set; }
        public string CurrencyName { get; set; } = string.Empty;
    }

    public class ReportNodeDto
    {
        /// <summary>Opaque full path to pass unchanged to IHbReporter.GetReportNodes.</summary>
        public string Path { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public decimal? Sum { get; set; }
        public bool HasChildren { get; set; }
    }

    public class OlapRowDto
    {
        public string[] RowHeaders { get; set; } = Array.Empty<string>();
        public string[] ColumnHeaders { get; set; } = Array.Empty<string>();
        public string[] PageHeaders { get; set; } = Array.Empty<string>();
        public decimal Value { get; set; }
    }

    public class OlapResultDto
    {
        public string Code { get; set; } = string.Empty;

        public string DimensionName { get; set; } = string.Empty;
        public HbOlapDetailLevel DetailLevel { get; set; }
        public string[] RowFields { get; set; } = Array.Empty<string>();
        public string[] ColumnFields { get; set; } = Array.Empty<string>();
        public string[] PageFields { get; set; } = Array.Empty<string>();
        public string DataField { get; set; } = string.Empty;
        public HbOlapConsolidationFunction ConsolidationFunction { get; set; }
        public List<OlapRowDto> Rows { get; set; } = new();
    }

    public sealed class OlapExportDto
    {
        public string[] RowFields { get; set; } = Array.Empty<string>();
        public string[] ColumnFields { get; set; } = Array.Empty<string>();
        public string[] PageFields { get; set; } = Array.Empty<string>();
        public List<OlapRowDto> Rows { get; set; } = new();
    }

    public sealed class MergeExpenseArticleRequest
    {
        public int DestinationId { get; set; }
    }

    public sealed class MoveExpenseArticleRequest
    {
        public int GroupId { get; set; }
    }
}
