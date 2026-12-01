using Attendance.Domain.Identity;
using Attendance.Domain.Time;

namespace Attendance.Domain.Shifts;

public sealed class Shift
{
    private Shift(ShiftId id, TenantId tenantId, EmployeeId employeeId, ClockTime start)
    {
        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        Start = start;
        WorkDate = WorkDates.Of(start);
        Status = ShiftStatus.Open;
    }

    private Shift()
    {
        Start = ClockTime.External(default, string.Empty);
    }

    public ShiftId Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public DateOnly WorkDate { get; private set; }

    public ClockTime Start { get; private set; }

    public ClockTime? End { get; private set; }

    public ShiftStatus Status { get; private set; }

    public TimeSpan? Duration { get; private set; }

    public static Shift Open(ShiftId id, TenantId tenantId, EmployeeId employeeId, ClockTime clockIn)
    {
        ArgumentNullException.ThrowIfNull(clockIn);

        return new Shift(id, tenantId, employeeId, clockIn);
    }

    public CloseShiftResult Close(ClockTime clockOut, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(clockOut);

        if (Status is not (ShiftStatus.Open or ShiftStatus.MissingClockOut))
        {
            return new ShiftNotOpen(Id, Status);
        }

        var elapsed = clockOut.Moment - Start.Moment;
        if (elapsed <= TimeSpan.Zero)
        {
            return new ClockOutNotAfterClockIn(Start.Moment, clockOut.Moment);
        }

        if (elapsed > limit)
        {
            Status = ShiftStatus.MissingClockOut;
            return new ShiftExceededLimit(Id, elapsed, limit);
        }

        End = clockOut;
        Duration = elapsed;
        Status = ShiftStatus.Closed;
        return new ShiftClosed(Id, elapsed);
    }

    public bool FlagIfOpenLongerThan(TimeSpan limit, DateTimeOffset now) => now - Start.Moment > limit && FlagMissingClockOut();

    public bool FlagMissingClockOut()
    {
        if (Status != ShiftStatus.Open)
        {
            return false;
        }

        Status = ShiftStatus.MissingClockOut;
        return true;
    }
}
