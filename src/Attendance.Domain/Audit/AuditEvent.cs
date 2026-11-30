using Attendance.Domain.Identity;

namespace Attendance.Domain.Audit;

public sealed class AuditEvent
{
    public AuditEvent(
        AuditEventId id,
        TenantId tenantId,
        DateTimeOffset at,
        string actor,
        string action,
        string entity,
        string data,
        string? correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(data);

        Id = id;
        TenantId = tenantId;
        At = at;
        Actor = actor;
        Action = action;
        Entity = entity;
        Data = data;
        CorrelationId = correlationId;
    }

    public AuditEventId Id { get; }

    public TenantId TenantId { get; }

    public DateTimeOffset At { get; }

    public string Actor { get; }

    public string Action { get; }

    public string Entity { get; }

    public string Data { get; }

    public string? CorrelationId { get; }
}
