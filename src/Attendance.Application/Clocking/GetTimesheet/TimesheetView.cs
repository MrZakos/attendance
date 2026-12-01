namespace Attendance.Application.Clocking.GetTimesheet;

public sealed record TimesheetView(DateOnly From, DateOnly To, string TimeZoneId, IReadOnlyList<TimesheetDay> Days, long TotalSeconds) : TimesheetResult;
