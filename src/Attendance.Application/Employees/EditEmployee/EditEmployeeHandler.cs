using Attendance.Application.Accounts;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.EditEmployee;

public sealed class EditEmployeeHandler(EmployeeReader reader, IEmployeeRoster roster, IAccountDirectory accounts, ITeamDirectory teams)
    : ICommandHandler<EditEmployeeCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(EditEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var displayName = command.DisplayName?.Trim();
        if (string.IsNullOrEmpty(displayName) || displayName.Length > AddEmployeeHandler.LongestDisplayName)
        {
            return new EmployeeInvalid("displayName");
        }

        if (command.TeamId == Guid.Empty)
        {
            return new EmployeeInvalid("teamId");
        }

        TeamId? team = command.TeamId is { } id ? new TeamId(id) : null;
        if (team is { } wanted && !await teams.ExistsAsync(command.Company, wanted, cancellationToken))
        {
            return new EmployeeTeamNotFound();
        }

        return await accounts.UnderCompanyLockAsync<EmployeeResult>(command.Company, async token =>
        {
            if (await reader.FindAsync(command.Company, command.Employee, token) is not { } current)
            {
                return new EmployeeNotFound();
            }

            var renamed = !string.Equals(current.DisplayName, displayName, StringComparison.Ordinal);
            var moved = current.Team != team;
            if (!string.Equals(current.Version, command.ExpectedVersion, StringComparison.Ordinal))
            {
                return renamed || moved ? new EmployeeStale() : new EmployeeAnswered(current);
            }

            if (!renamed && !moved)
            {
                return new EmployeeAnswered(current);
            }

            var audit = EmployeeAudit.Entry(
                command.Admin,
                "employee.edited",
                current.Id,
                new
                {
                    Before = new { current.DisplayName, TeamId = current.Team?.Value },
                    After = new { DisplayName = displayName, TeamId = team?.Value },
                });
            await roster.ChangeTeamAsync(command.Company, current.Id, team, audit, token);
            if (renamed)
            {
                await accounts.RenameAsync(current.User, displayName, CancellationToken.None);
            }

            return new EmployeeAnswered(await reader.RequireAsync(command.Company, current.Id, CancellationToken.None));
        }, cancellationToken);
    }
}
