using Attendance.Application.Messaging;

namespace Attendance.Application.Teams.ListTeams;

public sealed class ListTeamsHandler(ITeamDirectory teams) : IQueryHandler<ListTeamsQuery, IReadOnlyList<TeamView>>
{
    public Task<IReadOnlyList<TeamView>> HandleAsync(ListTeamsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return teams.ListAsync(query.Company, cancellationToken);
    }
}
