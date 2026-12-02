using System.Linq.Expressions;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Domain.Audit;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Audit;

internal sealed class EfAuditReads(AttendanceDbContext db) : IAuditReads
{
    public static readonly Expression<Func<AuditEvent, AuditEntryView>> View =
        entry => new AuditEntryView(entry.Id, entry.At, entry.Actor, entry.Action, entry.Entity, entry.Data, entry.CorrelationId);

    public async Task<IReadOnlyList<AuditEntryView>> ListAsync(TenantId company, AuditFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var events = db.AuditEvents.AsNoTracking()
            .Where(entry => entry.TenantId == company && entry.At >= filter.From && entry.At < filter.Until);
        if (filter.Actor is { } actor)
        {
            events = events.Where(entry => entry.Actor == actor);
        }

        if (filter.Action is { } action)
        {
            events = events.Where(entry => entry.Action == action);
        }

        if (filter.After is { } after)
        {
            events = events.Where(entry => entry.At < after.At || (entry.At == after.At && entry.Id < after.Event));
        }

        return await events
            .OrderByDescending(entry => entry.At)
            .ThenByDescending(entry => entry.Id)
            .Take(filter.Take)
            .Select(View)
            .ToListAsync(cancellationToken);
    }
}
