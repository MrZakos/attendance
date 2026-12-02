using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public static class ShiftScope
{
    public static async Task<bool> AllowsAsync(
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
}
