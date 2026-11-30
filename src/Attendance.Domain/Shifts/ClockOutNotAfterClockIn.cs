namespace Attendance.Domain.Shifts;

public sealed record ClockOutNotAfterClockIn(DateTimeOffset ClockIn, DateTimeOffset ClockOut) : CloseShiftResult;
