namespace Attendance.Api.Audit;

public sealed record AuditPageResponse(AuditEventResponse[] Items, string? Next);
