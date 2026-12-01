namespace Attendance.Application.Clocking.GetTimesheet;

public sealed record TimesheetDay(DateOnly Date, IReadOnlyList<ShiftView> Shifts, long TotalSeconds);
