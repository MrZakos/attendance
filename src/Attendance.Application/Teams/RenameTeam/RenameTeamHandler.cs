using Attendance.Application.Messaging;

namespace Attendance.Application.Teams.RenameTeam;

public sealed class RenameTeamHandler(ITeamDirectory teams) : ICommandHandler<RenameTeamCommand, TeamResult>
{
    public async Task<TeamResult> HandleAsync(RenameTeamCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (TeamNames.Clean(command.Name) is not { } name)
        {
            return new TeamRejected("name");
        }

        return await teams.RenameAsync(
            command.Company,
            command.Team,
            name,
            command.ExpectedVersion,
            before => TeamAudit.Entry(command.Admin, "team.renamed", command.Team, new { From = before, To = name }),
            cancellationToken);
    }
}
