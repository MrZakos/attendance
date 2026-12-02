using Attendance.Domain.Identity;
using Attendance.Domain.Time;

namespace Attendance.Domain.Shifts;

public sealed class Shift
{
    public static readonly TimeSpan LongestEditedShift = TimeSpan.FromHours(24);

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

    public bool IsManual { get; private set; }

    public bool IsCorrected { get; private set; }

    public int Revision { get; private set; }

    public static Shift Open(ShiftId id, TenantId tenantId, EmployeeId employeeId, ClockTime clockIn)
    {
        ArgumentNullException.ThrowIfNull(clockIn);

        return new Shift(id, tenantId, employeeId, clockIn);
    }

    public static ShiftEditResult AddManual(ShiftId id, TenantId tenantId, EmployeeId employeeId, ClockTime start, ClockTime end)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);

        if (Refusal(start, end) is { } refused)
        {
            return refused;
        }

        var shift = new Shift(id, tenantId, employeeId, start) { IsManual = true };
        shift.Finish(end);
        return new ShiftEdited(shift);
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
            FlagMissingClockOut();
            return new ShiftExceededLimit(Id, elapsed, limit);
        }

        Finish(clockOut);
        Revision++;
        return new ShiftClosed(Id, elapsed);
    }

    public ShiftEditResult Correct(ClockTime? start, ClockTime? end)
    {
        if (Status == ShiftStatus.Voided)
        {
            return new ShiftAlreadyVoided(Id);
        }

        var newStart = start ?? Start;
        var newEnd = end ?? End;
        if (newEnd is not null && Refusal(newStart, newEnd) is { } refused)
        {
            return refused;
        }

        Start = newStart;
        WorkDate = WorkDates.Of(newStart);
        if (newEnd is not null)
        {
            Finish(newEnd);
        }

        IsCorrected = true;
        Revision++;
        return new ShiftEdited(this);
    }

    public ShiftEditResult Void()
    {
        if (Status == ShiftStatus.Voided)
        {
            return new ShiftAlreadyVoided(Id);
        }

        Status = ShiftStatus.Voided;
        Revision++;
        return new ShiftEdited(this);
    }

    public bool IsOpenLongerThan(TimeSpan limit, DateTimeOffset now) => Status == ShiftStatus.Open && now - Start.Moment > limit;

    public bool FlagIfOpenLongerThan(TimeSpan limit, DateTimeOffset now) => IsOpenLongerThan(limit, now) && FlagMissingClockOut();

    public bool FlagMissingClockOut()
    {
        if (Status != ShiftStatus.Open)
        {
            return false;
        }

        Status = ShiftStatus.MissingClockOut;
        Revision++;
        return true;
    }

    private static ShiftEditResult? Refusal(ClockTime start, ClockTime end)
    {
        var length = end.Moment - start.Moment;
        if (length <= TimeSpan.Zero)
        {
            return new ShiftEndNotAfterStart(start.Moment, end.Moment);
        }

        return length >= LongestEditedShift ? new ShiftTooLong(length, LongestEditedShift) : null;
    }

    private void Finish(ClockTime end)
    {
        End = end;
        Duration = end.Moment - Start.Moment;
        Status = ShiftStatus.Closed;
    }
}
