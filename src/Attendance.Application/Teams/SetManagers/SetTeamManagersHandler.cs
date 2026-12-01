using Attendance.Application.Accounts;
using Attendance.Application.Messaging;
using Attendance.Domain.Identity;

namespace Attendance.Application.Teams.SetManagers;

public sealed class SetTeamManagersHandler(ITeamDirectory teams, IAccountDirectory accounts) : ICommandHandler<SetTeamManagersCommand, TeamResult>
{
    public const int MostManagers = 20;

    public async Task<TeamResult> HandleAsync(SetTeamManagersCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.EmployeeIds is not { Count: <= MostManagers } requested || requested.Contains(Guid.Empty))
        {
            return new TeamRejected("employeeIds");
        }

        var managers = requested.Distinct().Select(id => new EmployeeId(id)).ToList();
        return await accounts.UnderCompanyLockAsync(command.Company, async token =>
        {
            var change = await teams.ReplaceManagersAsync(
                command.Company,
                command.Team,
                managers,
                command.ExpectedVersion,
                before => TeamAudit.Entry(
                    command.Admin,
                    "team.managers-replaced",
                    command.Team,
                    new { Before = before.Select(employee => employee.Value), After = managers.Select(employee => employee.Value) }),
                token);
            if (change.Result is TeamAnswered)
            {
                await accounts.SyncManagerRolesAsync(command.Company, change.CompanyManagers, token);
            }

            return change.Result;
        }, CancellationToken.None);
    }
}
