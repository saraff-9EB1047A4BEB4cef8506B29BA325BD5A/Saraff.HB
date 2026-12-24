using System;

namespace HB.Contracts
{
    public interface IHbOlapReportProvider : IDisposable
    {
        IHbOlapReport[] GetOlapReports(HbOlapDetailLevel level, DateTime? startDate, DateTime? endDate);
    }
}
