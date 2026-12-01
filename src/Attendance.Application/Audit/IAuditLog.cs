using Attendance.Domain.Identity;

namespace Attendance.Application.Audit;

public interface IAuditLog
{
    Task WriteAsync(TenantId company, AuditEntry entry, CancellationToken cancellationToken);

    Task WritePlatformAsync(AuditEntry entry, CancellationToken cancellationToken);
}
