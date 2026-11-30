using Attendance.Domain.Shifts;
using static Attendance.Domain.Tests.Moments;

namespace Attendance.Domain.Tests;

public sealed class ShiftTests
{
    [Fact]
    public void OpeningTakesTheWorkDateFromTheLocalClockIn()
    {
        var shift = OpenShift("2026-11-30T23:30:00+01:00");

        shift.WorkDate.ShouldBe(new DateOnly(2026, 11, 30));
        shift.Status.ShouldBe(ShiftStatus.Open);
        shift.End.ShouldBeNull();
    }

    [Fact]
    public void ClosingWithinTheLimitRecordsTheElapsedTime()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");

        var result = shift.Close(External("2026-11-30T16:30:00+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>().Duration.ShouldBe(TimeSpan.FromHours(8.5));
        shift.Status.ShouldBe(ShiftStatus.Closed);
        shift.Duration.ShouldBe(TimeSpan.FromHours(8.5));
        shift.End!.Moment.ShouldBe(At("2026-11-30T16:30:00+01:00"));
    }

    [Fact]
    public void ClosingTwiceIsRefused()
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");
        shift.Close(External("2026-11-30T12:00:00+01:00"), FourteenHours);

        var result = shift.Close(External("2026-11-30T13:00:00+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftNotOpen>().Status.ShouldBe(ShiftStatus.Closed);
    }

    [Theory]
    [InlineData("2026-11-30T08:00:00+01:00")]
    [InlineData("2026-11-30T07:59:59+01:00")]
    public void ClockOutNotAfterClockInIsRefusedAndTheShiftStaysOpen(string clockOut)
    {
        var shift = OpenShift("2026-11-30T08:00:00+01:00");

        var result = shift.Close(External(clockOut), FourteenHours);

        result.ShouldBeOfType<ClockOutNotAfterClockIn>();
        shift.Status.ShouldBe(ShiftStatus.Open);
    }

    [Fact]
    public void ExactlyTheLimitStillCloses()
    {
        var shift = OpenShift("2026-11-30T06:00:00+01:00");

        var result = shift.Close(External("2026-11-30T20:00:00+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>().Duration.ShouldBe(FourteenHours);
    }

    [Fact]
    public void OneSecondPastTheLimitIsFlaggedWithoutAnEndTime()
    {
        var shift = OpenShift("2026-11-30T06:00:00+01:00");

        var result = shift.Close(External("2026-11-30T20:00:01+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftExceededLimit>().Elapsed.ShouldBe(FourteenHours + TimeSpan.FromSeconds(1));
        shift.Status.ShouldBe(ShiftStatus.MissingClockOut);
        shift.End.ShouldBeNull();
        shift.Duration.ShouldBeNull();
    }

    [Fact]
    public void ClockOutWithinTheLimitWinsAgainstAnEarlierSweep()
    {
        var shift = OpenShift("2026-11-30T06:00:00+01:00");
        shift.FlagIfOpenLongerThan(FourteenHours, At("2026-11-30T20:00:02+01:00")).ShouldBeTrue();

        var result = shift.Close(External("2026-11-30T19:59:59+01:00"), FourteenHours);

        result.ShouldBeOfType<ShiftClosed>();
        shift.Status.ShouldBe(ShiftStatus.Closed);
    }

    [Fact]
    public void SweepLeavesAShiftAtExactlyTheLimitOpen()
    {
        var shift = OpenShift("2026-11-30T06:00:00+01:00");

        shift.FlagIfOpenLongerThan(FourteenHours, At("2026-11-30T20:00:00+01:00")).ShouldBeFalse();

        shift.Status.ShouldBe(ShiftStatus.Open);
    }

    [Fact]
    public void SweepIgnoresClosedShifts()
    {
        var shift = OpenShift("2026-11-30T06:00:00+01:00");
        shift.Close(External("2026-11-30T10:00:00+01:00"), FourteenHours);

        shift.FlagIfOpenLongerThan(FourteenHours, At("2026-12-02T06:00:00+01:00")).ShouldBeFalse();

        shift.Status.ShouldBe(ShiftStatus.Closed);
    }
}
