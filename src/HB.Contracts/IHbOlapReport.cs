using System;

namespace HB.Contracts
{
    public interface IHbOlapReport : IDisposable
    {
        string Code { get; }

        string DimensionName { get; }

        HbOlapDetailLevel DetailLevel { get; }

        string[] RowFields { get; }

        string[] ColumnFields { get; }

        string[] PageFields { get; }

        string DataField { get; }

        HbOlapConsolidationFunction ConsolidationFunction { get; }

        IReadOnlyList<OlapRowDto> GetData();

        /// <summary>Returns detailed rows and their axes, independently of <see cref="DetailLevel"/>.</summary>
        OlapExportDto GetExportData();
    }
}
