using Attendance.Application.Audit;
using Attendance.Application.Identity;
using Attendance.Application.Persistence;
using Attendance.Application.Teams;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Attendance.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Teams;

internal sealed class EfTeamDirectory(AttendanceDbContext db, IUnitOfWork unitOfWork, IIdGenerator ids, TimeProvider clock) : ITeamDirectory
{
    private const string RowVersion = "RowVersion";

    public Task<IReadOnlyList<TeamView>> ListAsync(TenantId company, CancellationToken cancellationToken) =>
        ViewsAsync(company, null, cancellationToken);

    public Task<bool> ExistsAsync(TenantId company, TeamId team, CancellationToken cancellationToken) =>
        db.Teams.AnyAsync(stored => stored.TenantId == company && stored.Id == team, cancellationToken);

    public async Task<TeamResult> AddAsync(Team team, AuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);

        db.Teams.Add(team);
        db.AuditEvents.Add(AuditRecords.Company(team.TenantId, audit, ids, clock));
        return await unitOfWork.CommitAsync(cancellationToken) switch
        {
            Committed => await AnswerAsync(team.TenantId, team.Id, cancellationToken),
            UniqueConflict { IndexName: TeamConfiguration.UniqueName } => new TeamNameTaken(),
            UniqueConflict or ConcurrencyConflict => throw new InvalidOperationException("A new team conflicted unexpectedly."),
        };
    }

    public async Task<TeamResult> RenameAsync(
        TenantId company,
        TeamId team,
        string name,
        string? expectedVersion,
        Func<string, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(describe);

        if (await db.Teams.SingleOrDefaultAsync(stored => stored.TenantId == company && stored.Id == team, cancellationToken) is not { } stored)
        {
            return new TeamNotFound();
        }

        var version = db.Entry(stored).Property<byte[]>(RowVersion);
        if (!RowVersions.Matches(version.CurrentValue, expectedVersion))
        {
            return new TeamStale();
        }

        if (string.Equals(stored.Name, name, StringComparison.Ordinal))
        {
            return await AnswerAsync(company, team, cancellationToken);
        }

        var before = stored.Name;
        stored.Rename(name);
        db.AuditEvents.Add(AuditRecords.Company(company, describe(before), ids, clock));
        return await unitOfWork.CommitAsync(cancellationToken) switch
        {
            Committed => await AnswerAsync(company, team, cancellationToken),
            ConcurrencyConflict => new TeamStale(),
            UniqueConflict { IndexName: TeamConfiguration.UniqueName } => new TeamNameTaken(),
            UniqueConflict => throw new InvalidOperationException("Renaming a team conflicted unexpectedly."),
        };
    }

    public async Task<TeamManagersChange> ReplaceManagersAsync(
        TenantId company,
        TeamId team,
        IReadOnlyCollection<EmployeeId> managers,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(managers);
        ArgumentNullException.ThrowIfNull(describe);

        if (!await ExistsAsync(company, team, cancellationToken))
        {
            return new TeamManagersChange(new TeamNotFound(), []);
        }

        var wanted = managers.ToList();
        var people = await db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && wanted.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.UserId, employee.Status })
            .ToListAsync(cancellationToken);
        if (people.Count != wanted.Count)
        {
            return new TeamManagersChange(new TeamEmployeeNotFound(), []);
        }

        if (people.Exists(person => person.Status != EmployeeStatus.Active))
        {
            return new TeamManagersChange(new TeamEmployeeInactive(), []);
        }

        var current = await db.TeamManagers.Where(link => link.TenantId == company && link.TeamId == team).ToListAsync(cancellationToken);
        var removed = current.Where(link => !wanted.Contains(link.EmployeeId)).ToList();
        var added = wanted.Where(manager => !current.Exists(link => link.EmployeeId == manager)).ToList();
        if (removed.Count > 0 || added.Count > 0)
        {
            db.TeamManagers.RemoveRange(removed);
            db.TeamManagers.AddRange(added.Select(manager => new TeamManager(company, team, manager)));
            db.AuditEvents.Add(AuditRecords.Company(company, describe([.. current.Select(link => link.EmployeeId)]), ids, clock));
            if (await unitOfWork.CommitAsync(cancellationToken) is not Committed)
            {
                throw new InvalidOperationException("Team managers changed while the company lock was held.");
            }
        }

        var involved = current.Select(link => link.EmployeeId).Concat(wanted).Distinct().ToList();
        return new TeamManagersChange(await AnswerAsync(company, team, cancellationToken), await StandingsAsync(company, involved, cancellationToken));
    }

    private async Task<IReadOnlyList<ManagerStanding>> StandingsAsync(TenantId company, List<EmployeeId> involved, CancellationToken cancellationToken)
    {
        var managing = await db.TeamManagers.AsNoTracking()
            .Where(link => link.TenantId == company && involved.Contains(link.EmployeeId))
            .Select(link => link.EmployeeId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var accounts = await db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && involved.Contains(employee.Id))
            .Select(employee => new { employee.Id, employee.UserId })
            .ToListAsync(cancellationToken);
        return [.. accounts.Select(account => new ManagerStanding(account.UserId, managing.Contains(account.Id)))];
    }

    private async Task<TeamResult> AnswerAsync(TenantId company, TeamId team, CancellationToken cancellationToken) =>
        (await ViewsAsync(company, team, cancellationToken)).SingleOrDefault() is { } view ? new TeamAnswered(view) : new TeamNotFound();

    private async Task<IReadOnlyList<TeamView>> ViewsAsync(TenantId company, TeamId? only, CancellationToken cancellationToken)
    {
        var teamRows = db.Teams.AsNoTracking().Where(team => team.TenantId == company);
        var links = db.TeamManagers.AsNoTracking().Where(link => link.TenantId == company);
        var staff = db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && employee.TeamId != null && employee.Status == EmployeeStatus.Active);
        if (only is { } id)
        {
            teamRows = teamRows.Where(team => team.Id == id);
            links = links.Where(link => link.TeamId == id);
            staff = staff.Where(employee => employee.TeamId == id);
        }

        var teams = await teamRows
            .OrderBy(team => team.Name)
            .Select(team => new { team.Id, team.Name, Version = EF.Property<byte[]>(team, RowVersion) })
            .ToListAsync(cancellationToken);
        var managers = await links.Select(link => new { link.TeamId, link.EmployeeId }).ToListAsync(cancellationToken);
        var members = await staff
            .GroupBy(employee => employee.TeamId)
            .Select(group => new { Team = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return
        [
            .. teams.Select(team => new TeamView(
                team.Id,
                team.Name,
                [.. managers.Where(link => link.TeamId == team.Id).Select(link => link.EmployeeId)],
                members.Find(group => group.Team == team.Id)?.Count ?? 0,
                RowVersions.Encode(team.Version))),
        ];
    }
}
