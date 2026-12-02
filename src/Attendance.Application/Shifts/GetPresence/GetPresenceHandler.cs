using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.GetPresence;

public sealed class GetPresenceHandler(IShiftViews views, IShiftScope scope, ITeamDirectory teams, IClockSettings settings, IAccountDirectory accounts)
    : IQueryHandler<GetPresenceQuery, PresenceResult>
{
    public async Task<PresenceResult> HandleAsync(GetPresenceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        TeamId? team = query.TeamId is { } id ? new TeamId(id) : null;
        if (team is { } wanted && !await ShiftScope.ReachesTeamAsync(scope, teams, query.Company, query.Actor, query.ActsAsAdmin, wanted, cancellationToken))
        {
            return new PresenceNotFound();
        }

        var present = await views.PresentAsync(query.Company, new ShiftAudience(query.Actor, query.ActsAsAdmin), team, cancellationToken);
        return new PresenceListed(
            await ShiftListItems.NamedAsync(accounts, query.Company, present, cancellationToken),
            await CompanyZones.OfAsync(settings, query.Company, cancellationToken));
    }
}
