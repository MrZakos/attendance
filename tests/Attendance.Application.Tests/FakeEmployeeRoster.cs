using Attendance.Application.Audit;
using Attendance.Application.Employees;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeEmployeeRoster : IEmployeeRoster
{
    private readonly Dictionary<EmployeeId, int> _versions = [];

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

    public Task<IReadOnlyList<EmployeeRecord>> FindManyAsync(
        TenantId company,
        IReadOnlyCollection<string> personnelNumbers,
        IReadOnlyCollection<UserId> users,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeeRecord>>([.. Employees
            .Where(employee => employee.TenantId == company
                && (personnelNumbers.Contains(employee.PersonnelNumber, StringComparer.OrdinalIgnoreCase) || users.Contains(employee.UserId)))
            .Select(Record)]);

    public Task<EmployeeSaveResult> AddAsync(Employee employee, AuditEntry audit, CancellationToken cancellationToken)
    {
        var result = NextSave;
        NextSave = new EmployeeSaved();
        if (result is EmployeeSaved)
        {
            Employees.Add(employee);
            Audit.Add(audit);
        }

        return Task.FromResult(result);
    }

    public Task ChangeTeamAsync(TenantId company, EmployeeId employee, TeamId? team, AuditEntry audit, CancellationToken cancellationToken)
    {
        Stored(company, employee).AssignTo(team);
        Touch(employee);
        Audit.Add(audit);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<EmployeeRecord>> ListAsync(TenantId company, EmployeeListFilter filter, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmployeeRecord>>(
        [
            .. Employees
                .Where(employee => employee.TenantId == company
                    && (filter.Team is null || employee.TeamId == filter.Team)
                    && (filter.Status is null || employee.Status == filter.Status)
                    && (filter.After is null || string.CompareOrdinal(employee.PersonnelNumber, filter.After) > 0))
                .OrderBy(employee => employee.PersonnelNumber, StringComparer.Ordinal)
                .Take(filter.Limit)
                .Select(Record),
        ]);

    public Task<EmployeeRecord?> FindAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult(Employees.Where(stored => stored.TenantId == company && stored.Id == employee).Select(Record).FirstOrDefault());

    public Task DeactivateAsync(
        TenantId company,
        EmployeeId employee,
        Func<EmployeeDeactivation, IReadOnlyList<AuditEntry>> describe,
        CancellationToken cancellationToken)
    {
        var stored = Stored(company, employee);
        if (stored.Status == EmployeeStatus.Active)
        {
            stored.Deactivate();
            Touch(employee);
            Audit.AddRange(describe(new EmployeeDeactivation([], [])));
        }

        return Task.CompletedTask;
    }

    public Task ReactivateAsync(TenantId company, EmployeeId employee, AuditEntry audit, CancellationToken cancellationToken)
    {
        var stored = Stored(company, employee);
        if (stored.Status == EmployeeStatus.Inactive)
        {
            stored.Reactivate();
            Touch(employee);
            Audit.Add(audit);
        }

        return Task.CompletedTask;
    }

    private Employee Stored(TenantId company, EmployeeId employee) =>
        Employees.Single(stored => stored.TenantId == company && stored.Id == employee);

    private void Touch(EmployeeId employee) => _versions[employee] = _versions.GetValueOrDefault(employee) + 1;

    private EmployeeRecord Record(Employee employee) =>
        new(employee.Id, employee.UserId, employee.PersonnelNumber, employee.TeamId, employee.Status, $"r{_versions.GetValueOrDefault(employee.Id)}");
}
