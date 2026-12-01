using Attendance.Application.Audit;
using Attendance.Application.Employees;
using Attendance.Application.Identity;
using Attendance.Application.Persistence;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Employees;

internal sealed class EfEmployeeRoster(AttendanceDbContext db, IUnitOfWork unitOfWork, IIdGenerator ids, TimeProvider clock) : IEmployeeRoster
{
    private const string PersonnelNumberIndex = "UX_Employees_PersonnelNumber";
    private const string AccountIndex = "UX_Employees_UserId";

    public Task<EmployeeLink?> FindByPersonnelNumberAsync(TenantId company, string personnelNumber, CancellationToken cancellationToken) =>
        db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && employee.PersonnelNumber == personnelNumber)
            .Select(employee => new EmployeeLink(employee.Id, employee.UserId, employee.TeamId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsEmployedAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        db.Employees.AnyAsync(employee => employee.TenantId == company && employee.UserId == user, cancellationToken);

    public async Task<EmployeeSaveResult> AddAsync(Employee employee, AuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(employee);

        db.Employees.Add(employee);
        db.AuditEvents.Add(AuditRecords.Company(employee.TenantId, audit, ids, clock));
        return await unitOfWork.CommitAsync(cancellationToken) switch
        {
            Committed => new EmployeeSaved(),
            UniqueConflict { IndexName: PersonnelNumberIndex } => new PersonnelNumberConflict(),
            UniqueConflict { IndexName: AccountIndex } => new AccountAlreadyEmployed(),
            UniqueConflict => await AlreadyStoredAsync(employee, cancellationToken),
            ConcurrencyConflict => throw new InvalidOperationException("A new employee cannot conflict on a row version."),
        };
    }

    public Task AssignTeamAsync(TenantId company, EmployeeId employee, TeamId team, CancellationToken cancellationToken) =>
        db.Employees
            .Where(stored => stored.TenantId == company && stored.Id == employee)
            .ExecuteUpdateAsync(setters => setters.SetProperty(stored => stored.TeamId, (TeamId?)team), cancellationToken);

    private async Task<EmployeeSaveResult> AlreadyStoredAsync(Employee employee, CancellationToken cancellationToken) =>
        await db.Employees.AsNoTracking().AnyAsync(stored => stored.TenantId == employee.TenantId && stored.Id == employee.Id, cancellationToken)
            ? new EmployeeSaved()
            : throw new InvalidOperationException("A new employee conflicted on an unexpected key.");
}
