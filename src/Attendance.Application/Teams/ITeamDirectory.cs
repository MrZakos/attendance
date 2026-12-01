using Attendance.Application.Audit;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;

namespace Attendance.Application.Teams;

public interface ITeamDirectory
{
    Task<IReadOnlyList<TeamView>> ListAsync(TenantId company, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(TenantId company, TeamId team, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<UserId>> CompanyManagersAsync(TenantId company, CancellationToken cancellationToken);

    Task<TeamResult> AddAsync(Team team, AuditEntry audit, CancellationToken cancellationToken);

    Task<TeamResult> RenameAsync(
        TenantId company,
        TeamId team,
        string name,
        string? expectedVersion,
        Func<string, AuditEntry> describe,
        CancellationToken cancellationToken);

    Task<TeamManagersChange> ReplaceManagersAsync(
        TenantId company,
        TeamId team,
        IReadOnlyCollection<EmployeeId> managers,
        string? expectedVersion,
        Func<IReadOnlyList<EmployeeId>, AuditEntry> describe,
        CancellationToken cancellationToken);
}
