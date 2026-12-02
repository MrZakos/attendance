using System.Globalization;
using Attendance.Application.Clocking;
using Attendance.Application.Clocking.GetTimesheet;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Application.Tests;

public sealed class TimesheetHandlerTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private readonly FakeAttendanceReads _reads = new() { Standing = new EmployeeStanding(new EmployeeId(Guid.NewGuid()), true) };

    [Fact]
    public async Task EveryDayIsListedAndOnlyClosedShiftsCount()
    {
        _reads.Shifts.Add(Closed("2026-12-01T08:00:00+01:00", "2026-12-01T12:00:00.9+01:00"));
        _reads.Shifts.Add(Closed("2026-12-01T13:00:00+01:00", "2026-12-01T17:30:00+01:00"));
        _reads.Shifts.Add(View(ShiftStatus.MissingClockOut, "2026-12-03T08:00:00+01:00", null));
        _reads.Shifts.Add(View(ShiftStatus.Open, "2026-12-04T08:00:00+01:00", null));

        var sheet = (await Read("2026-12-01", "2026-12-07")).ShouldBeOfType<TimesheetView>();

        sheet.Days.Count.ShouldBe(7);
        sheet.Days[0].TotalSeconds.ShouldBe((4 * 3600) + (4 * 3600) + 1800);
        sheet.Days[2].TotalSeconds.ShouldBe(0);
        sheet.Days[3].Shifts.ShouldHaveSingleItem().Status.ShouldBe(ShiftStatus.Open);
        sheet.TotalSeconds.ShouldBe(sheet.Days[0].TotalSeconds);
    }

    [Theory]
    [InlineData("2026-12-07", "2026-12-01")]
    [InlineData("2026-12-01", "2027-01-01")]
    public async Task BackwardsOrTooLongRangesAreRejected(string from, string to) =>
        (await Read(from, to)).ShouldBeOfType<TimesheetRangeRejected>().Field.ShouldBe("to");

    [Fact]
    public async Task AccountWithoutAnEmployeeRecordGetsNoTimesheet()
    {
        _reads.Standing = null;

        (await Read("2026-12-01", "2026-12-01")).ShouldBeOfType<TimesheetNotAnEmployee>();
    }

    private static DateTimeOffset At(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private static ShiftView Closed(string start, string end) =>
        View(ShiftStatus.Closed, start, end);

    private static ShiftView View(ShiftStatus status, string start, string? end)
    {
        var started = ClockTime.External(At(start), "time.now");
        var ended = end is null ? null : ClockTime.External(At(end), "time.now");
        return new ShiftView(new ShiftId(Guid.NewGuid()), status, DateOnly.FromDateTime(started.Moment.DateTime), started, ended, ended is null ? null : ended.Moment - started.Moment, false, false, 0);
    }

    private Task<TimesheetResult> Read(string from, string to) =>
        new GetTimesheetHandler(_reads, new FakeClockSettings()).HandleAsync(
            new GetTimesheetQuery(Company, new UserId(Guid.NewGuid()), DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture)),
            TestContext.Current.CancellationToken);
}
