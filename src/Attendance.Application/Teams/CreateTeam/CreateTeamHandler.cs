using Attendance.Application.Identity;
using Attendance.Application.Messaging;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;

namespace Attendance.Application.Teams.CreateTeam;

public sealed class CreateTeamHandler(ITeamDirectory teams, IIdGenerator ids) : ICommandHandler<CreateTeamCommand, TeamResult>
{
    public async Task<TeamResult> HandleAsync(CreateTeamCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (TeamNames.Clean(command.Name) is not { } name)
        {
            return new TeamRejected("name");
        }

        var team = new Team(new TeamId(ids.NewId()), command.Company, name);
        return await teams.AddAsync(team, TeamAudit.Entry(command.Admin, "team.created", team.Id, new { Name = name }), cancellationToken);
    }
}
