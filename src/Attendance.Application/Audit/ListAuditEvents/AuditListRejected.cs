namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record AuditListRejected(string Field) : AuditListResult;
