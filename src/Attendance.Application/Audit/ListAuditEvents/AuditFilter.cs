namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record AuditFilter(DateTimeOffset From, DateTimeOffset Until, string? Actor, string? Action, AuditCursor? After, int Take);
