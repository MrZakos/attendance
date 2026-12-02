using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public static class ShiftScope
{
    public static async Task<bool> MayReadAsync(
        IShiftScope scope,
        TenantId company,
        UserId actor,
        bool actsAsAdmin,
        ShiftOwner owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(owner);

        return actsAsAdmin
            || owner.User == actor
            || (owner.Team is { } team && await scope.ManagesAsync(company, actor, team, cancellationToken));
    }

    public static async Task<bool> ReachesTeamAsync(
        IShiftScope scope,
        ITeamDirectory teams,
        TenantId company,
        UserId actor,
        bool actsAsAdmin,
        TeamId team,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(teams);

        return team.Value != Guid.Empty
            && (actsAsAdmin ? await teams.ExistsAsync(company, team, cancellationToken) : await scope.ManagesAsync(company, actor, team, cancellationToken));
    }

    public static async Task<bool> MayChangeAsync(
        IShiftScope scope,
        TenantId company,
        UserId actor,
        bool actsAsAdmin,
        ShiftOwner owner,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(owner);

        return actsAsAdmin
            || (owner.Team is { } team && await scope.ManagesAsync(company, actor, team, cancellationToken))
            || (owner.User == actor && await scope.ManagesAnyTeamAsync(company, actor, cancellationToken));
    }
}
