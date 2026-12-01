namespace Attendance.Api.Clocking;

public sealed record TimesheetDayResponse(DateOnly Date, IReadOnlyList<ShiftResponse> Shifts, long TotalSeconds);
