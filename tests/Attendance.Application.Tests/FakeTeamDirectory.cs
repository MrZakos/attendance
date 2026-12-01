using Attendance.Application.Audit;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;

namespace Attendance.Application.Tests;

internal sealed class FakeTeamDirectory : ITeamDirectory
{
    public const string Version = "v1";

    public Dictionary<TeamId, Team> Teams { get; } = [];

    public Dictionary<TeamId, List<EmployeeId>> Managers { get; } = [];

    public Dictionary<EmployeeId, UserId> Accounts { get; } = [];

    public HashSet<EmployeeId> Inactive { get; } = [];

    public List<AuditEntry> Audit { get; } = [];

    public Task<IReadOnlyList<TeamView>> ListAsync(TenantId company, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TeamView>>([.. Teams.Values.Select(View)]);

    public Task<bool> ExistsAsync(TenantId company, TeamId team, CancellationToken cancellationToken) =>
        Task.FromResult(Teams.ContainsKey(team));

    public Task<TeamResult> AddAsync(Team team, AuditEntry audit, CancellationToken cancellationToken)
    {
        if (Teams.Values.Any(stored => string.Equals(stored.Name, team.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult<TeamResult>(new TeamNameTaken());
        }

        Teams[team.Id] = team;
        Audit.Add(audit);
        return Task.FromResult<TeamResult>(new TeamAnswered(View(team)));
    }

    public Task<TeamResult> RenameAsync(
        TenantId company,
        TeamId team,
        string name,
        string? expectedVersion,
        Func<string, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        if (!Teams.TryGetValue(team, out var stored))
        {
            return Task.FromResult<TeamResult>(new TeamNotFound());
        }

        if (!string.Equals(expectedVersion, Version, StringComparison.Ordinal))
        {
            return Task.FromResult<TeamResult>(new TeamStale());
        }

        var before = stored.Name;
        stored.Rename(name);
        Audit.Add(describe(before));
        return Task.FromResult<TeamResult>(new TeamAnswered(View(stored)));
    }

    public Task<TeamManagersChange> ReplaceManagersAsync(
        TenantId company,
        TeamId team,
        IReadOnlyCollection<EmployeeId> managers,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        if (!Teams.TryGetValue(team, out var stored))
        {
            return Task.FromResult(new TeamManagersChange(new TeamNotFound(), []));
        }

        if (managers.Any(manager => !Accounts.ContainsKey(manager)))
        {
            return Task.FromResult(new TeamManagersChange(new TeamEmployeeNotFound(), []));
        }

        if (managers.Any(Inactive.Contains))
        {
            return Task.FromResult(new TeamManagersChange(new TeamEmployeeInactive(), []));
        }

        var before = Managers.GetValueOrDefault(team) ?? [];
        Managers[team] = [.. managers];
        Audit.Add(describe(before));
        var standings = before.Concat(managers)
            .Distinct()
            .Select(employee => new ManagerStanding(Accounts[employee], Managers.Values.Any(list => list.Contains(employee))))
            .ToList();
        return Task.FromResult(new TeamManagersChange(new TeamAnswered(View(stored)), standings));
    }

    private TeamView View(Team team) => new(team.Id, team.Name, Managers.GetValueOrDefault(team.Id) ?? [], 0, Version);
}
