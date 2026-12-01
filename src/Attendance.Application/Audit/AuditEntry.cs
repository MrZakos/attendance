namespace Attendance.Application.Audit;

public sealed record AuditEntry(string Actor, string Action, string Entity, string Data);
