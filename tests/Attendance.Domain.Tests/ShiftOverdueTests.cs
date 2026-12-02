using System.Globalization;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Domain.Tests;

public sealed class ShiftOverdueTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-01T08:00:00+01:00", CultureInfo.InvariantCulture);
    private static readonly TimeSpan Limit = TimeSpan.FromHours(14);

    [Fact]
    public void AnOpenShiftIsOverdueOnlyPastTheLimitAndTheCheckChangesNothing()
    {
        var shift = Open();

        shift.IsOpenLongerThan(Limit, Start + Limit).ShouldBeFalse();
        shift.IsOpenLongerThan(Limit, Start + Limit + TimeSpan.FromTicks(1)).ShouldBeTrue();
        shift.Status.ShouldBe(ShiftStatus.Open);
        shift.Revision.ShouldBe(0);
    }

    [Fact]
    public void AFlaggedOrClosedShiftIsNeverOverdue()
    {
        var flagged = Open();
        flagged.FlagMissingClockOut().ShouldBeTrue();
        var closed = Open();
        closed.Close(ClockTime.External(Start.AddHours(8), "time.now"), Limit).ShouldBeOfType<ShiftClosed>();

        flagged.IsOpenLongerThan(Limit, Start.AddDays(2)).ShouldBeFalse();
        closed.IsOpenLongerThan(Limit, Start.AddDays(2)).ShouldBeFalse();
    }

    private static Shift Open() =>
        Shift.Open(new ShiftId(Guid.NewGuid()), new TenantId(Guid.NewGuid()), new EmployeeId(Guid.NewGuid()), ClockTime.External(Start, "time.now"));
}
