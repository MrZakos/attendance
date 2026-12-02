using Attendance.Domain.Identity;

namespace Attendance.Application.Audit.ListAuditEvents;

public interface IAuditReads
{
    Task<IReadOnlyList<AuditEntryView>> ListAsync(TenantId company, AuditFilter filter, CancellationToken cancellationToken);
}
