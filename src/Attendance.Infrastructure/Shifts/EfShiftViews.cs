using Attendance.Application.Clocking;
using Attendance.Application.Shifts;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Shifts;

internal sealed class EfShiftViews(AttendanceDbContext db) : IShiftViews
{
    public async Task<IReadOnlyList<ListedShift>> ShiftsAsync(TenantId company, ShiftAudience audience, ShiftFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var rows = Visible(company, audience).Where(row => row.Shift.WorkDate >= filter.From && row.Shift.WorkDate <= filter.To);
        if (filter.Employee is { } employee)
        {
            rows = rows.Where(row => row.Employee.Id == employee);
        }

        if (filter.Team is { } team)
        {
            rows = rows.Where(row => row.Employee.TeamId == team);
        }

        rows = filter.Mark switch
        {
            ShiftMark.MissingClockOut => rows.Where(row => row.Shift.Status == ShiftStatus.MissingClockOut),
            ShiftMark.Manual => rows.Where(row => row.Shift.IsManual),
            ShiftMark.Corrected => rows.Where(row => row.Shift.IsCorrected),
            ShiftMark.Voided => rows.Where(row => row.Shift.Status == ShiftStatus.Voided),
            _ => rows,
        };
        if (filter.After is { } after)
        {
            rows = rows.Where(row => row.Shift.Start.Moment > after.Start || (row.Shift.Start.Moment == after.Start && row.Shift.Id > after.Shift));
        }

        var found = await rows.OrderBy(row => row.Shift.Start.Moment).ThenBy(row => row.Shift.Id).Take(filter.Take).ToListAsync(cancellationToken);
        return [.. found.Select(Listed)];
    }

    public async Task<IReadOnlyList<ListedShift>> PresentAsync(TenantId company, ShiftAudience audience, TeamId? team, CancellationToken cancellationToken)
    {
        var rows = Visible(company, audience).Where(row => row.Shift.Status == ShiftStatus.Open);
        if (team is { } wanted)
        {
            rows = rows.Where(row => row.Employee.TeamId == wanted);
        }

        var found = await rows.OrderBy(row => row.Shift.Start.Moment).ThenBy(row => row.Shift.Id).ToListAsync(cancellationToken);
        return [.. found.Select(Listed)];
    }

    public async Task<Reach> ReachAsync(TenantId company, ShiftAudience audience, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audience);

        var teams = db.Teams.AsNoTracking().Where(team => team.TenantId == company);
        var employees = db.Employees.AsNoTracking().Where(employee => employee.TenantId == company);
        if (!audience.Everyone)
        {
            var managed = db.TeamManagers
                .Where(link => link.TenantId == company
                    && db.Employees.Any(manager => manager.TenantId == company && manager.Id == link.EmployeeId && manager.UserId == audience.Actor))
                .Select(link => link.TeamId);
            teams = teams.Where(team => managed.Contains(team.Id));
            employees = employees.Where(employee => employee.UserId == audience.Actor
                || (employee.TeamId != null && managed.Contains(employee.TeamId.Value)));
        }

        var reachedTeams = await teams
            .OrderBy(team => team.Name)
            .ThenBy(team => team.Id)
            .Select(team => new ReachableTeam(team.Id, team.Name))
            .ToListAsync(cancellationToken);
        var reachedEmployees = await employees
            .OrderBy(employee => employee.PersonnelNumber)
            .ThenBy(employee => employee.Id)
            .Select(employee => new ReachableEmployee(employee.Id, employee.UserId, employee.PersonnelNumber, employee.TeamId, employee.Status == EmployeeStatus.Active))
            .ToListAsync(cancellationToken);
        return new Reach(reachedTeams, reachedEmployees);
    }

    private static ListedShift Listed(ShiftRow row) =>
        new(ShiftView.From(row.Shift), row.Employee.Id, row.Employee.UserId, row.Employee.PersonnelNumber, row.Employee.TeamId);

    private IQueryable<ShiftRow> Visible(TenantId company, ShiftAudience audience)
    {
        ArgumentNullException.ThrowIfNull(audience);

        var rows = from shift in db.Shifts.AsNoTracking()
                   join employee in db.Employees.AsNoTracking()
                       on new { shift.TenantId, shift.EmployeeId } equals new { employee.TenantId, EmployeeId = employee.Id }
                   where shift.TenantId == company
                   select new ShiftRow { Shift = shift, Employee = employee };
        return audience.Everyone
            ? rows
            : rows.Where(row => row.Employee.UserId == audience.Actor
                || db.TeamManagers.Any(link => link.TenantId == company
                    && link.TeamId == row.Employee.TeamId
                    && db.Employees.Any(manager => manager.TenantId == company && manager.Id == link.EmployeeId && manager.UserId == audience.Actor)));
    }

    private sealed class ShiftRow
    {
        public required Shift Shift { get; init; }

        public required Employee Employee { get; init; }
    }
}
