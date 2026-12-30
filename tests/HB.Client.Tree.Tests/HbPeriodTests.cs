using HB.Client.Tree;
using Xunit;

namespace HB.Client.Tree.Tests;

public sealed class HbPeriodTests
{
    [Theory]
    [InlineData(HbPeriod.Kind.CurrentDay, 0)]
    [InlineData(HbPeriod.Kind.PreviousDay, -1)]
    [InlineData(HbPeriod.Kind.DayBeforeYesterday, -2)]
    public void DayPeriods_ResolveToUnspecifiedCalendarDates(HbPeriod.Kind kind, int offset)
    {
        var (from, to) = new HbPeriod { PeriodKind = kind }.Resolve();
        var expected = DateTime.Today.AddDays(offset).Date;

        Assert.Equal(DateTimeKind.Unspecified, from.Kind);
        Assert.Equal(DateTimeKind.Unspecified, to.Kind);
        Assert.Equal(expected, from);
        Assert.Equal(expected, to);
    }

    [Theory]
    [InlineData(HbPeriod.Kind.CurrentMonth)]
    [InlineData(HbPeriod.Kind.PreviousMonth)]
    [InlineData(HbPeriod.Kind.MonthBeforeLast)]
    [InlineData(HbPeriod.Kind.CurrentQuarter)]
    [InlineData(HbPeriod.Kind.PreviousQuarter)]
    [InlineData(HbPeriod.Kind.QuarterBeforeLast)]
    [InlineData(HbPeriod.Kind.CurrentYear)]
    [InlineData(HbPeriod.Kind.PreviousYear)]
    [InlineData(HbPeriod.Kind.YearBeforeLast)]
    public void CalendarPeriods_ResolveToUnspecifiedMidnightDates(HbPeriod.Kind kind)
    {
        var (from, to) = new HbPeriod { PeriodKind = kind }.Resolve();

        Assert.Equal(DateTimeKind.Unspecified, from.Kind);
        Assert.Equal(DateTimeKind.Unspecified, to.Kind);
        Assert.Equal(from.Date, from);
        Assert.Equal(to.Date, to);
        Assert.True(from <= to);
    }

    [Fact]
    public void CustomPeriod_NormalizesTimesToCalendarDates()
    {
        var (from, to) = new HbPeriod
        {
            PeriodKind = HbPeriod.Kind.Custom,
            From = new DateTime(2026, 12, 30, 22, 30, 0, DateTimeKind.Local),
            To = new DateTime(2026, 12, 30, 1, 15, 0, DateTimeKind.Local)
        }.Resolve();

        Assert.Equal(new DateTime(2026, 12, 30), from);
        Assert.Equal(new DateTime(2026, 12, 30), to);
        Assert.Equal(DateTimeKind.Unspecified, from.Kind);
        Assert.Equal(DateTimeKind.Unspecified, to.Kind);
    }

    [Fact]
    public void CustomPeriod_WithoutBounds_ReturnsUnspecifiedMinAndMaxDates()
    {
        var (from, to) = new HbPeriod { PeriodKind = HbPeriod.Kind.Custom }.Resolve();

        Assert.Equal(DateTime.MinValue.Date, from);
        Assert.Equal(DateTime.MaxValue.Date, to);
        Assert.Equal(DateTimeKind.Unspecified, from.Kind);
        Assert.Equal(DateTimeKind.Unspecified, to.Kind);
    }
}
