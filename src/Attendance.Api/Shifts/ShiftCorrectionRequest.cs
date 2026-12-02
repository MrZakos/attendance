namespace Attendance.Api.Shifts;

public sealed record ShiftCorrectionRequest(string? Start, string? End, string? Reason);
