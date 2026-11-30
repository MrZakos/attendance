using Attendance.Domain.Shifts;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ShiftDaylightSavingTests
{
    [Theory]
    [InlineData("2026-03-28T22:00:00+01:00", "2026-03-29T06:00:00+02:00", 7)]
    [InlineData("2026-10-24T22:00:00+02:00", "2026-10-25T06:00:00+01:00", 9)]
    [InlineData("2027-03-27T22:00:00+01:00", "2027-03-28T06:00:00+02:00", 7)]
    [InlineData("2027-10-30T22:00:00+02:00", "2027-10-31T06:00:00+01:00", 9)]
    public void NightShiftAcrossAChangeCountsTheHoursActuallyWorked(string clockIn, string clockOut, int hours)
    {
        var shift = OpenShift(clockIn);

        var result = shift.Close(External(clockOut), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>().Duration.ShouldBe(TimeSpan.FromHours(hours));
    }

    [Fact]
    public void RepeatedAutumnHourCountsByInstantNotByWallClock()
    {
        var shift = OpenShift("2026-10-25T02:50:00+02:00");

        var result = shift.Close(External("2026-10-25T02:10:00+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>().Duration.ShouldBe(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public void ReversedOrderInsideTheRepeatedHourIsRefused()
    {
        var shift = OpenShift("2026-10-25T02:10:00+01:00");

        var result = shift.Close(External("2026-10-25T02:50:00+02:00"), FourteenHours);

        result.ShouldBeOfType<ClockOutNotAfterClockIn>();
    }

    [Fact]
    public void LimitIsElapsedTimeAcrossTheAutumnChange()
    {
        var shift = OpenShift("2026-10-24T18:00:00+02:00");

        var result = shift.Close(External("2026-10-25T07:30:00+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftExceededLimit>().Elapsed.ShouldBe(TimeSpan.FromHours(14.5));
    }

    [Fact]
    public void LimitIsElapsedTimeAcrossTheSpringChange()
    {
        var shift = OpenShift("2026-03-28T18:00:00+01:00");

        var result = shift.Close(External("2026-03-29T08:30:00+02:00"), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>().Duration.ShouldBe(TimeSpan.FromHours(13.5));
    }

    [Fact]
    public void NightShiftOverTheMonthEndBelongsToTheMonthItStarted()
    {
        var shift = OpenShift("2026-10-31T22:00:00+01:00");

        shift.Close(External("2026-11-01T06:00:00+01:00"), FourteenHours);

        shift.WorkDate.ShouldBe(new DateOnly(2026, 10, 31));
    }
}
