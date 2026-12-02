namespace Attendance.Domain.Shifts;

public sealed record ShiftEndNotAfterStart(DateTimeOffset Start, DateTimeOffset End) : ShiftEditResult;
