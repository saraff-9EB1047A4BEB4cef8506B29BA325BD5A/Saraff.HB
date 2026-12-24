using System;

namespace HB.Contracts
{
    public interface IHbReportProvider : IDisposable
    {
        IHbReporter GetReporter(DateTime? startDate, DateTime? endDate);
    }
}
