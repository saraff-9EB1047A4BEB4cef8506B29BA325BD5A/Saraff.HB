using System;

namespace HB.Contracts
{
    public interface IHbReporter : IDisposable
    {
        IReadOnlyList<ReportNodeDto> GetReportNodes(string? path);
    }
}
