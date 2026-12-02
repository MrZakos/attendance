namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record AuditPage(IReadOnlyList<AuditEntryView> Items, string? Next);
