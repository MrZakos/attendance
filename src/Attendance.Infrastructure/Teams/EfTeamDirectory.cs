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

        var (stored, refusal) = await CheckedAsync(company, team, expectedVersion, cancellationToken);
        if (stored is null)
        {
            return refusal!;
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
        string? expectedVersion,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(managers);
        ArgumentNullException.ThrowIfNull(describe);

        db.ChangeTracker.Clear();
        var result = await ReplaceAsync(company, team, [.. managers], expectedVersion, describe, cancellationToken);
        return new TeamManagersChange(result, await CompanyManagersAsync(company, CancellationToken.None));
    }

    private async Task<TeamResult> ReplaceAsync(
        TenantId company,
        TeamId team,
        List<EmployeeId> wanted,
        string? expectedVersion,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        if (await db.Teams.SingleOrDefaultAsync(stored => stored.TenantId == company && stored.Id == team, cancellationToken) is not { } stored)
        {
            return new TeamNotFound();
        }

        var current = await db.TeamManagers.Where(link => link.TenantId == company && link.TeamId == team).ToListAsync(cancellationToken);
        var removed = current.Where(link => !wanted.Contains(link.EmployeeId)).ToList();
        var added = wanted.Where(manager => !current.Exists(link => link.EmployeeId == manager)).ToList();
        var unchanged = removed.Count == 0 && added.Count == 0;
        if (!RowVersions.Matches(db.Entry(stored).Property<byte[]>(RowVersion).CurrentValue, expectedVersion))
        {
            return unchanged ? await AnswerAsync(company, team, CancellationToken.None) : new TeamStale();
        }

        var statuses = await db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && wanted.Contains(employee.Id))
            .Select(employee => employee.Status)
            .ToListAsync(cancellationToken);
        if (statuses.Count != wanted.Count)
        {
            return new TeamEmployeeNotFound();
        }

        if (statuses.Exists(status => status != EmployeeStatus.Active))
        {
            return new TeamEmployeeInactive();
        }

        if (unchanged)
        {
            return await AnswerAsync(company, team, CancellationToken.None);
        }

        db.TeamManagers.RemoveRange(removed);
        db.TeamManagers.AddRange(added.Select(manager => new TeamManager(company, team, manager)));
        db.Entry(stored).Property(saved => saved.Name).IsModified = true;
        db.AuditEvents.Add(AuditRecords.Company(company, describe([.. current.Select(link => link.EmployeeId)]), ids, clock));
        return await unitOfWork.CommitAsync(cancellationToken) switch
        {
            Committed => await AnswerAsync(company, team, CancellationToken.None),
            ConcurrencyConflict => new TeamStale(),
            UniqueConflict => throw new InvalidOperationException("Team managers conflicted while the company lock was held."),
        };
    }

    private async Task<(Team? Team, TeamResult? Refusal)> CheckedAsync(
        TenantId company,
        TeamId team,
        string? expectedVersion,
        CancellationToken cancellationToken)
    {
        if (await db.Teams.SingleOrDefaultAsync(stored => stored.TenantId == company && stored.Id == team, cancellationToken) is not { } stored)
        {
            return (null, new TeamNotFound());
        }

        return RowVersions.Matches(db.Entry(stored).Property<byte[]>(RowVersion).CurrentValue, expectedVersion)
            ? (stored, null)
            : (null, new TeamStale());
    }

    private async Task<IReadOnlyCollection<UserId>> CompanyManagersAsync(TenantId company, CancellationToken cancellationToken) =>
        await (from link in db.TeamManagers.AsNoTracking()
               join employee in db.Employees.AsNoTracking() on link.EmployeeId equals employee.Id
               where link.TenantId == company && employee.TenantId == company
               select employee.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

    private async Task<TeamResult> AnswerAsync(TenantId company, TeamId team, CancellationToken cancellationToken) =>
        (await ViewsAsync(company, team, cancellationToken)).SingleOrDefault() is { } view ? new TeamAnswered(view) : new TeamNotFound();

    private async Task<IReadOnlyList<TeamView>> ViewsAsync(TenantId company, TeamId? only, CancellationToken cancellationToken)
    {
        var teamRows = db.Teams.AsNoTracking().Where(team => team.TenantId == company);
        var links = db.TeamManagers.AsNoTracking().Where(link => link.TenantId == company);
        if (only is { } id)
        {
            teamRows = teamRows.Where(team => team.Id == id);
            links = links.Where(link => link.TeamId == id);
        }

        var teams = await teamRows
            .OrderBy(team => team.Name)
            .Select(team => new { team.Id, team.Name, Version = EF.Property<byte[]>(team, RowVersion) })
            .ToListAsync(cancellationToken);
        var managers = await links.Select(link => new { link.TeamId, link.EmployeeId }).ToListAsync(cancellationToken);
        return
        [
            .. teams.Select(team => new TeamView(
                team.Id,
                team.Name,
                [.. managers.Where(link => link.TeamId == team.Id).Select(link => link.EmployeeId).OrderBy(employee => employee.Value)],
                RowVersions.Encode(team.Version))),
        ];
    }
}
