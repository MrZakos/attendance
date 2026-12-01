using Attendance.Application.Audit;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Companies;

public interface ICompanyRegistry
{
    Task<bool> TryAddAsync(Tenant company, AuditEntry audit, CancellationToken cancellationToken);

    Task<CompanyRecord?> FindAsync(TenantId company, CancellationToken cancellationToken);

    Task<CompanyChangeResult> ChangeAsync(TenantId company, string? expectedVersion, Func<Tenant, AuditEntry> change, CancellationToken cancellationToken);
}
