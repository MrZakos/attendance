namespace Attendance.Api.Shifts;

public sealed record ShiftCorrectionRequest(string? Reason, string? Start = null, string? End = null);
