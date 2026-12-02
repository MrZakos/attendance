using Attendance.Domain.Identity;

namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record AuditCursor(DateTimeOffset At, AuditEventId Event);
