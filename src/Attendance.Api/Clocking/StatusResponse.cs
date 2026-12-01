namespace Attendance.Api.Clocking;

public sealed record StatusResponse(string State, DateTimeOffset? Since, ShiftResponse? OpenShift, IReadOnlyList<ShiftResponse> FlaggedShifts, string TimeZone);
