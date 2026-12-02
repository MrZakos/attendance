namespace Attendance.Api.Employees;

public sealed record ExportedSessionResponse(DateTimeOffset SignedInAt, DateTimeOffset ExpiresAt);
