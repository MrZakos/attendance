using Attendance.Application.Audit;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public interface IEmployeeRoster
{
    Task<EmployeeLink?> FindByPersonnelNumberAsync(TenantId company, string personnelNumber, CancellationToken cancellationToken);

    Task<bool> IsEmployedAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmployeeRecord>> FindManyAsync(
        TenantId company,
        IReadOnlyCollection<string> personnelNumbers,
        IReadOnlyCollection<UserId> users,
        CancellationToken cancellationToken);

    Task<EmployeeSaveResult> AddAsync(Employee employee, AuditEntry audit, CancellationToken cancellationToken);

    Task ChangeTeamAsync(TenantId company, EmployeeId employee, TeamId? team, AuditEntry audit, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmployeeRecord>> ListAsync(TenantId company, EmployeeListFilter filter, CancellationToken cancellationToken);

    Task<EmployeeRecord?> FindAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken);

    Task DeactivateAsync(
        TenantId company,
        EmployeeId employee,
        Func<EmployeeDeactivation, IReadOnlyList<AuditEntry>> describe,
        CancellationToken cancellationToken);

    Task ReactivateAsync(TenantId company, EmployeeId employee, AuditEntry audit, CancellationToken cancellationToken);
}
