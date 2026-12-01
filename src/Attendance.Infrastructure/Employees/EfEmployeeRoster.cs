using Attendance.Application.Audit;
using Attendance.Application.Employees;
using Attendance.Application.Identity;
using Attendance.Application.Persistence;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Employees;

internal sealed class EfEmployeeRoster(AttendanceDbContext db, IUnitOfWork unitOfWork, IIdGenerator ids, TimeProvider clock) : IEmployeeRoster
{
    private const string PersonnelNumberIndex = "UX_Employees_PersonnelNumber";
    private const string AccountIndex = "UX_Employees_UserId";
    private const string RowVersion = "RowVersion";
    private const int MostAttempts = 3;

    public Task<EmployeeLink?> FindByPersonnelNumberAsync(TenantId company, string personnelNumber, CancellationToken cancellationToken) =>
        db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && employee.PersonnelNumber == personnelNumber)
            .Select(employee => new EmployeeLink(employee.Id, employee.UserId, employee.TeamId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsEmployedAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        db.Employees.AnyAsync(employee => employee.TenantId == company && employee.UserId == user, cancellationToken);

    public Task<IReadOnlyList<EmployeeRecord>> FindManyAsync(
        TenantId company,
        IReadOnlyCollection<string> personnelNumbers,
        IReadOnlyCollection<UserId> users,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(personnelNumbers);
        ArgumentNullException.ThrowIfNull(users);

        var numbers = personnelNumbers.ToList();
        var accounts = users.ToList();
        return RecordsAsync(
            db.Employees.AsNoTracking().Where(employee => employee.TenantId == company && (numbers.Contains(employee.PersonnelNumber) || accounts.Contains(employee.UserId))),
            cancellationToken);
    }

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

    public async Task ChangeTeamAsync(TenantId company, EmployeeId employee, TeamId? team, AuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audit);

        db.ChangeTracker.Clear();
        var stored = await db.Employees.SingleAsync(candidate => candidate.TenantId == company && candidate.Id == employee, cancellationToken);
        stored.AssignTo(team);
        db.AuditEvents.Add(AuditRecords.Company(company, audit, ids, clock));
        await CommitAsync("Changing an employee's team", cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeRecord>> ListAsync(TenantId company, EmployeeListFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var rows = db.Employees.AsNoTracking().Where(employee => employee.TenantId == company);
        if (filter.Team is { } team)
        {
            rows = rows.Where(employee => employee.TeamId == team);
        }

        if (filter.Status is { } status)
        {
            rows = rows.Where(employee => employee.Status == status);
        }

        if (filter.After is { } after)
        {
            rows = rows.Where(employee => employee.PersonnelNumber.CompareTo(after) > 0);
        }

        return await RecordsAsync(rows.OrderBy(employee => employee.PersonnelNumber).Take(filter.Limit), cancellationToken);
    }

    public async Task<EmployeeRecord?> FindAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        (await RecordsAsync(db.Employees.AsNoTracking().Where(stored => stored.TenantId == company && stored.Id == employee), cancellationToken))
            .SingleOrDefault();

    public async Task DeactivateAsync(
        TenantId company,
        EmployeeId employee,
        Func<EmployeeDeactivation, IReadOnlyList<AuditEntry>> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(describe);

        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var stored = await db.Employees.SingleAsync(candidate => candidate.TenantId == company && candidate.Id == employee, cancellationToken);
            var open = await db.Shifts.Where(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status == ShiftStatus.Open)
                .ToListAsync(cancellationToken);
            var links = await db.TeamManagers.Where(link => link.TenantId == company && link.EmployeeId == employee).ToListAsync(cancellationToken);
            if (stored.Status == EmployeeStatus.Inactive && open.Count == 0 && links.Count == 0)
            {
                return;
            }

            stored.Deactivate();
            var flagged = open.Where(shift => shift.FlagMissingClockOut()).Select(shift => shift.Id).ToList();
            var managed = links.Select(link => link.TeamId).ToList();
            db.TeamManagers.RemoveRange(links);
            foreach (var team in await db.Teams.Where(candidate => candidate.TenantId == company && managed.Contains(candidate.Id)).ToListAsync(cancellationToken))
            {
                db.Entry(team).Property(saved => saved.Name).IsModified = true;
            }

            db.AuditEvents.AddRange(describe(new EmployeeDeactivation(flagged, managed)).Select(entry => AuditRecords.Company(company, entry, ids, clock)));
            switch (await unitOfWork.CommitAsync(cancellationToken))
            {
                case Committed:
                    return;
                case ConcurrencyConflict when attempt < MostAttempts:
                    continue;
                default:
                    throw new InvalidOperationException("Deactivating an employee kept conflicting with other changes.");
            }
        }
    }

    public async Task ReactivateAsync(TenantId company, EmployeeId employee, AuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audit);

        db.ChangeTracker.Clear();
        var stored = await db.Employees.SingleAsync(candidate => candidate.TenantId == company && candidate.Id == employee, cancellationToken);
        if (stored.Status == EmployeeStatus.Active)
        {
            return;
        }

        stored.Reactivate();
        db.AuditEvents.Add(AuditRecords.Company(company, audit, ids, clock));
        await CommitAsync("Reactivating an employee", cancellationToken);
    }

    private async Task CommitAsync(string operation, CancellationToken cancellationToken)
    {
        if (await unitOfWork.CommitAsync(cancellationToken) is not Committed)
        {
            throw new InvalidOperationException($"{operation} conflicted with another change.");
        }
    }

    private static async Task<IReadOnlyList<EmployeeRecord>> RecordsAsync(IQueryable<Employee> rows, CancellationToken cancellationToken)
    {
        var found = await rows
            .Select(employee => new
            {
                employee.Id,
                employee.UserId,
                employee.PersonnelNumber,
                employee.TeamId,
                employee.Status,
                Version = EF.Property<byte[]>(employee, RowVersion),
            })
            .ToListAsync(cancellationToken);
        return [.. found.Select(employee => new EmployeeRecord(
            employee.Id,
            employee.UserId,
            employee.PersonnelNumber,
            employee.TeamId,
            employee.Status,
            RowVersions.Encode(employee.Version)))];
    }

    private async Task<EmployeeSaveResult> AlreadyStoredAsync(Employee employee, CancellationToken cancellationToken) =>
        await db.Employees.AsNoTracking().AnyAsync(stored => stored.TenantId == employee.TenantId && stored.Id == employee.Id, cancellationToken)
            ? new EmployeeSaved()
            : throw new InvalidOperationException("A new employee conflicted on an unexpected key.");
}
