using HB.Localization;

namespace HB.Client.Tree
{
    public sealed class HbPeriod
    {
        public enum Kind
        {
            CurrentMonth,
            PreviousMonth,
            MonthBeforeLast,
            CurrentQuarter,
            PreviousQuarter,
            QuarterBeforeLast,
            CurrentYear,
            PreviousYear,
            YearBeforeLast,
            Custom,
            CurrentDay,
            PreviousDay,
            DayBeforeYesterday
        }

        public Kind PeriodKind { get; set; } = Kind.CurrentMonth;

        public DateTime? From { get; set; }

        public DateTime? To { get; set; }

        public (DateTime From, DateTime To) Resolve()
        {
            var today = DateTime.Today;
            var first = new DateTime(today.Year, today.Month, 1);
            var (from, to) = PeriodKind switch
            {
                Kind.CurrentDay => (today, today),
                Kind.PreviousDay => (today.AddDays(-1), today.AddDays(-1)),
                Kind.DayBeforeYesterday => (today.AddDays(-2), today.AddDays(-2)),
                Kind.CurrentMonth => (first, first.AddMonths(1).AddDays(-1)),
                Kind.PreviousMonth => (first.AddMonths(-1), first.AddDays(-1)),
                Kind.MonthBeforeLast => (first.AddMonths(-2), first.AddMonths(-1).AddDays(-1)),
                Kind.CurrentQuarter => Quarter(0),
                Kind.PreviousQuarter => Quarter(-1),
                Kind.QuarterBeforeLast => Quarter(-2),
                Kind.CurrentYear => (new DateTime(today.Year, 1, 1), new DateTime(today.Year, 12, 31)),
                Kind.PreviousYear => (new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year - 1, 12, 31)),
                Kind.YearBeforeLast => (new DateTime(today.Year - 2, 1, 1), new DateTime(today.Year - 2, 12, 31)),
                Kind.Custom => (From ?? DateTime.MinValue, To ?? DateTime.MaxValue),
                _ => (first, first.AddMonths(1).AddDays(-1))
            };
            return (DateTime.SpecifyKind(from.Date, DateTimeKind.Unspecified),
                DateTime.SpecifyKind(to.Date, DateTimeKind.Unspecified));
        }

        public override string ToString() => PeriodKind switch
        {
            Kind.CurrentDay => HbText.Get(HbKeys.Tree.Period.Today),
            Kind.PreviousDay => HbText.Get(HbKeys.Tree.Period.Yesterday),
            Kind.DayBeforeYesterday => HbText.Get(HbKeys.Tree.Period.DayBeforeYesterday),
            Kind.CurrentMonth => HbText.Get(HbKeys.Tree.Period.CurrentMonth),
            Kind.PreviousMonth => HbText.Get(HbKeys.Tree.Period.PreviousMonth),
            Kind.MonthBeforeLast => HbText.Get(HbKeys.Tree.Period.MonthBeforeLast),
            Kind.CurrentQuarter => HbText.Get(HbKeys.Tree.Period.CurrentQuarter),
            Kind.PreviousQuarter => HbText.Get(HbKeys.Tree.Period.PreviousQuarter),
            Kind.QuarterBeforeLast => HbText.Get(HbKeys.Tree.Period.QuarterBeforeLast),
            Kind.CurrentYear => HbText.Get(HbKeys.Tree.Period.CurrentYear),
            Kind.PreviousYear => HbText.Get(HbKeys.Tree.Period.PreviousYear),
            Kind.YearBeforeLast => HbText.Get(HbKeys.Tree.Period.YearBeforeLast),
            Kind.Custom => $"{From:yyyy-MM-dd} – {To:yyyy-MM-dd}",
            _ => string.Empty
        };

        private static (DateTime, DateTime) Quarter(int offset)
        {
            var today = DateTime.Today;
            var startMonth = (today.Month - 1) / 3 * 3 + 1;
            var start = new DateTime(today.Year, startMonth, 1).AddMonths(offset * 3);
            var end = start.AddMonths(3).AddDays(-1);
            return (start, end);
        }
    }
}
