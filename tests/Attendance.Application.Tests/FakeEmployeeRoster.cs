using Attendance.Application.Audit;
using Attendance.Application.Employees;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeEmployeeRoster : IEmployeeRoster
{
    public List<Employee> Employees { get; } = [];

    public List<AuditEntry> Audit { get; } = [];

    public EmployeeSaveResult NextSave { get; set; } = new EmployeeSaved();

    public Task<EmployeeLink?> FindByPersonnelNumberAsync(TenantId company, string personnelNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Employees
            .Where(employee => employee.TenantId == company && string.Equals(employee.PersonnelNumber, personnelNumber, StringComparison.Ordinal))
            .Select(employee => new EmployeeLink(employee.Id, employee.UserId, employee.TeamId))
            .FirstOrDefault());

    public Task<bool> IsEmployedAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        Task.FromResult(Employees.Exists(employee => employee.TenantId == company && employee.UserId == user));

    public Task<EmployeeSaveResult> AddAsync(Employee employee, AuditEntry audit, CancellationToken cancellationToken)
    {
        if (NextSave is EmployeeSaved)
        {
            Employees.Add(employee);
            Audit.Add(audit);
        }

        return Task.FromResult(NextSave);
    }

    public Task MoveToTeamAsync(TenantId company, EmployeeId employee, TeamId team, AuditEntry audit, CancellationToken cancellationToken)
    {
        Employees.Single(stored => stored.TenantId == company && stored.Id == employee).AssignTo(team);
        Audit.Add(audit);
        return Task.CompletedTask;
    }
}
