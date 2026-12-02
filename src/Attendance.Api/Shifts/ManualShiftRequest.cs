namespace Attendance.Api.Shifts;

public sealed record ManualShiftRequest(Guid EmployeeId, string? Start, string? End, string? Reason);
