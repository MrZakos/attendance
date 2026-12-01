using Attendance.Application.Audit;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public interface IEmployeeRoster
{
    Task<EmployeeLink?> FindByPersonnelNumberAsync(TenantId company, string personnelNumber, CancellationToken cancellationToken);

    Task<bool> IsEmployedAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<EmployeeSaveResult> AddAsync(Employee employee, AuditEntry audit, CancellationToken cancellationToken);

    Task MoveToTeamAsync(TenantId company, EmployeeId employee, TeamId team, AuditEntry audit, CancellationToken cancellationToken);
}
