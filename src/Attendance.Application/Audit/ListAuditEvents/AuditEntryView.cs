using Attendance.Domain.Identity;

namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record AuditEntryView(AuditEventId Id, DateTimeOffset At, string Actor, string Action, string Entity, string Data, string? CorrelationId)
{
    public string? ActorName { get; init; }
}
