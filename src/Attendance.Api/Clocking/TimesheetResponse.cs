namespace Attendance.Api.Clocking;

public sealed record TimesheetResponse(DateOnly From, DateOnly To, string TimeZone, IReadOnlyList<TimesheetDayResponse> Days, long TotalSeconds);
