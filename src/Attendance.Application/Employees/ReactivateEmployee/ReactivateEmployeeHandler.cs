using Attendance.Application.Accounts;
using Attendance.Application.Messaging;

namespace Attendance.Application.Employees.ReactivateEmployee;

public sealed class ReactivateEmployeeHandler(EmployeeReader reader, IEmployeeRoster roster, IAccountDirectory accounts)
    : ICommandHandler<ReactivateEmployeeCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(ReactivateEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await accounts.UnderCompanyLockAsync<EmployeeResult>(command.Company, async token =>
        {
            if (await reader.FindAsync(command.Company, command.Employee, token) is not { } current)
            {
                return new EmployeeNotFound();
            }

            await roster.ReactivateAsync(command.Company, current.Id, EmployeeAudit.Entry(command.Admin, "employee.reactivated", current.Id, new { }), token);
            await accounts.SetActiveAsync(command.Company, current.User, active: true, CancellationToken.None);
            return new EmployeeAnswered(await reader.RequireAsync(command.Company, current.Id, CancellationToken.None));
        }, cancellationToken);
    }
}
