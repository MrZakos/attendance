using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.EditEmployee;

public sealed class EditEmployeeHandler(EmployeeReader reader, IEmployeeRoster roster, IAccountDirectory accounts, ITeamDirectory teams, IAuditLog audit)
    : ICommandHandler<EditEmployeeCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(EditEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (EmployeeNames.Clean(command.DisplayName) is not { } displayName)
        {
            return new EmployeeInvalid("displayName");
        }

        TeamId? team = command.TeamId is { } id ? new TeamId(id) : null;
        if (team is { } wanted && (wanted.Value == Guid.Empty || !await teams.ExistsAsync(command.Company, wanted, cancellationToken)))
        {
            return new EmployeeTeamNotFound();
        }

        var outcome = await accounts.UnderCompanyLockAsync(command.Company, token => EditAsync(command, displayName, team, token), cancellationToken);
        if (outcome.RenamedFrom is { } before)
        {
            await audit.WriteAsync(
                command.Company,
                EmployeeAudit.Entry(command.Admin, "employee.renamed", command.Employee, new { From = before, To = displayName }),
                CancellationToken.None);
        }

        return outcome.Result;
    }

    private async Task<EditOutcome> EditAsync(EditEmployeeCommand command, string displayName, TeamId? team, CancellationToken cancellationToken)
    {
        if (await reader.FindAsync(command.Company, command.Employee, cancellationToken) is not { } current)
        {
            return new EditOutcome(new EmployeeNotFound(), null);
        }

        var renamed = !string.Equals(current.DisplayName, displayName, StringComparison.Ordinal);
        var moved = current.Team != team;
        var (employeeVersion, accountVersion) = EmployeeVersion.Split(current.Version);
        var (expectedEmployee, expectedAccount) = EmployeeVersion.Split(command.ExpectedVersion);
        if ((moved && !string.Equals(employeeVersion, expectedEmployee, StringComparison.Ordinal))
            || (renamed && !string.Equals(accountVersion, expectedAccount, StringComparison.Ordinal)))
        {
            return new EditOutcome(new EmployeeStale(), null);
        }

        if (moved)
        {
            var entry = EmployeeAudit.Entry(
                command.Admin,
                "employee.team-changed",
                current.Id,
                new { From = current.Team?.Value, To = team?.Value });
            await roster.ChangeTeamAsync(command.Company, current.Id, team, entry, cancellationToken);
        }

        if (renamed)
        {
            await accounts.RenameAsync(command.Company, current.User, displayName, CancellationToken.None);
        }

        var answered = new EmployeeAnswered(await reader.RequireAsync(command.Company, current.Id, CancellationToken.None));
        return new EditOutcome(answered, renamed ? current.DisplayName : null);
    }

    private sealed record EditOutcome(EmployeeResult Result, string? RenamedFrom);
}
