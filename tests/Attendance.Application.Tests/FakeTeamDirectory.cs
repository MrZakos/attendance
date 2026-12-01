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
        string? expectedVersion,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken)
    {
        if (!Teams.TryGetValue(team, out var stored))
        {
            return Refused(new TeamNotFound());
        }

        var current = Managers.GetValueOrDefault(team) ?? [];
        if (!string.Equals(expectedVersion, Version, StringComparison.Ordinal))
        {
            return current.ToHashSet().SetEquals(managers) ? Answered(stored) : Refused(new TeamStale());
        }

        if (managers.Any(manager => !Accounts.ContainsKey(manager)))
        {
            return Refused(new TeamEmployeeNotFound());
        }

        if (managers.Any(Inactive.Contains))
        {
            return Refused(new TeamEmployeeInactive());
        }

        Audit.Add(describe(current));
        Managers[team] = [.. managers];
        return Answered(stored);
    }

    private Task<TeamManagersChange> Answered(Team team) => Refused(new TeamAnswered(View(team)));

    public Task<IReadOnlyCollection<UserId>> CompanyManagersAsync(TenantId company, CancellationToken cancellationToken) =>
        Task.FromResult(CompanyManagers());

    private Task<TeamManagersChange> Refused(TeamResult result) => Task.FromResult(new TeamManagersChange(result, CompanyManagers()));

    private IReadOnlyCollection<UserId> CompanyManagers() =>
        [.. Managers.Values.SelectMany(links => links).Distinct().Select(employee => Accounts[employee])];

    private TeamView View(Team team) => new(team.Id, team.Name, Managers.GetValueOrDefault(team.Id) ?? [], Version);
}
