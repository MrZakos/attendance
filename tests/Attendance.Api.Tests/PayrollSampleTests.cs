using Attendance.Api.Payroll;

namespace Attendance.Api.Tests;

public sealed class PayrollSampleTests
{
    [Theory]
    [InlineData(2026, 8, DayOfWeek.Saturday, 3)]
    [InlineData(2026, 11, DayOfWeek.Sunday, 2)]
    [InlineData(2026, 6, DayOfWeek.Monday, 1)]
    public void TheSampleCoversTheFirstThreeWeekdaysOfTheMonth(int year, int month, DayOfWeek firstDay, int firstWeekday)
    {
        var start = new DateOnly(year, month, 1);
        start.DayOfWeek.ShouldBe(firstDay);

        var days = PayrollSample.For(start).Select(row => row.Date).Distinct().Order().ToList();

        days.ShouldBe([new DateOnly(year, month, firstWeekday), new DateOnly(year, month, firstWeekday + 1), new DateOnly(year, month, firstWeekday + 2)]);
    }

    [Fact]
    public void EachDayRowAddsUpTheShiftRowsAboveIt()
    {
        var rows = PayrollSample.For(new DateOnly(2026, 11, 1));
        var days = rows.Where(row => string.Equals(row.Kind, PayrollSample.DayKind, StringComparison.Ordinal)).ToList();
        var shifts = rows.Where(row => string.Equals(row.Kind, PayrollSample.ShiftKind, StringComparison.Ordinal)).ToList();

        days.Count.ShouldBe(2 * PayrollSample.WorkDays);
        foreach (var day in days)
        {
            shifts.Where(shift => SamePersonAndDay(shift, day)).Sum(shift => shift.Hours).ShouldBe(day.Hours);
            day.Start.ShouldBeNull();
            day.End.ShouldBeNull();
        }

        shifts.ShouldAllBe(shift => shift.Hours == (decimal)(shift.End!.Value - shift.Start!.Value).TotalHours);
        days.Select(day => day.Hours).ShouldBe([8m, 8m, 8m, 8.5m, 8.5m, 8.5m]);
        shifts.Select(shift => shift.Flags).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ShouldBe([string.Empty, "corrected", "manual"]);
    }

    [Fact]
    public void TheSameMonthAlwaysGivesTheSameRows() =>
        PayrollSample.For(new DateOnly(2026, 2, 1)).ShouldBe(PayrollSample.For(new DateOnly(2026, 2, 1)));

    private static bool SamePersonAndDay(PayrollRow shift, PayrollRow day) =>
        string.Equals(shift.PersonnelNumber, day.PersonnelNumber, StringComparison.Ordinal) && shift.Date == day.Date;
}
