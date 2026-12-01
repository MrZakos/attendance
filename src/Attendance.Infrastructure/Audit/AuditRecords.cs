using System.Diagnostics;
using Attendance.Application.Audit;
using Attendance.Application.Identity;
using Attendance.Domain.Audit;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;

namespace Attendance.Infrastructure.Audit;

internal static class AuditRecords
{
    public static AuditEvent Company(TenantId company, AuditEntry entry, IIdGenerator ids, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new AuditEvent(
            new AuditEventId(ids.NewId()),
            company,
            clock.GetUtcNow(),
            entry.Actor,
            entry.Action,
            entry.Entity,
            entry.Data,
            Activity.Current?.Id);
    }

    public static PlatformAuditEvent Platform(AuditEntry entry, IIdGenerator ids, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new PlatformAuditEvent
        {
            Id = ids.NewId(),
            At = clock.GetUtcNow(),
            Actor = entry.Actor,
            Action = entry.Action,
            Entity = entry.Entity,
            Data = entry.Data,
            CorrelationId = Activity.Current?.Id,
        };
    }
}
