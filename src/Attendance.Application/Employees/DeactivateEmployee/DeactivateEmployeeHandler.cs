using Attendance.Application.Accounts;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;

namespace Attendance.Application.Employees.DeactivateEmployee;

public sealed class DeactivateEmployeeHandler(EmployeeReader reader, IEmployeeRoster roster, IAccountDirectory accounts, ITeamDirectory teams)
    : ICommandHandler<DeactivateEmployeeCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(DeactivateEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await accounts.UnderCompanyLockAsync<EmployeeResult>(command.Company, async token =>
        {
            if (await reader.FindAsync(command.Company, command.Employee, token) is not { } current)
            {
                return new EmployeeNotFound();
            }

            await roster.DeactivateAsync(
                command.Company,
                current.Id,
                deactivation => EmployeeAudit.Entry(
                    command.Admin,
                    "employee.deactivated",
                    current.Id,
                    new
                    {
                        FlaggedShifts = deactivation.FlaggedShifts.Select(shift => shift.Value),
                        ManagedTeams = deactivation.ManagedTeams.Select(team => team.Value),
                    }),
                token);
            await accounts.SetActiveAsync(current.User, active: false, CancellationToken.None);
            await accounts.SyncManagerRolesAsync(command.Company, await teams.CompanyManagersAsync(command.Company, CancellationToken.None), CancellationToken.None);
            return new EmployeeAnswered(await reader.RequireAsync(command.Company, current.Id, CancellationToken.None));
        }, cancellationToken);
    }
}
