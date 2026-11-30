using Attendance.Domain.Time;
using NodaTime;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ReportingPeriodTests
{
    [Theory]
    [InlineData(2026, 3, 743)]
    [InlineData(2026, 10, 745)]
    [InlineData(2026, 11, 720)]
    [InlineData(2027, 3, 743)]
    [InlineData(2027, 10, 745)]
    public void MonthLengthIncludesTheDaylightSavingHour(int year, int month, int hours)
    {
        var range = ReportingPeriod.ForMonth(new YearMonth(year, month), Zurich);

        range.Length.ShouldBe(TimeSpan.FromHours(hours));
    }

    [Fact]
    public void OctoberStartsInSummerTimeAndEndsInWinterTime()
    {
        var range = ReportingPeriod.ForMonth(new YearMonth(2026, 10), Zurich);

        range.StartInclusive.ShouldBe(At("2026-10-01T00:00:00+02:00"));
        range.StartInclusive.Offset.ShouldBe(TimeSpan.FromHours(2));
        range.EndExclusive.ShouldBe(At("2026-11-01T00:00:00+01:00"));
        range.EndExclusive.Offset.ShouldBe(TimeSpan.FromHours(1));
    }
}
