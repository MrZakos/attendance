namespace Attendance.Domain.Shifts;

public sealed record ShiftTooLong(TimeSpan Length, TimeSpan Longest) : ShiftEditResult;
