using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Messaging;

namespace Attendance.Application.Employees.ResetEmployeeSecondFactor;

public sealed class ResetEmployeeSecondFactorHandler(EmployeeReader reader, IAccountDirectory accounts, IAuditLog audit)
    : ICommandHandler<ResetEmployeeSecondFactorCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(ResetEmployeeSecondFactorCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var outcome = await accounts.UnderCompanyLockAsync(command.Company, token => ResetAsync(command, token), cancellationToken);
        if (outcome is { Result: EmployeeAnswered answered, Removed: { } removed })
        {
            await audit.WriteAsync(
                command.Company,
                EmployeeAudit.Entry(
                    command.Admin,
                    "employee.second-factor-reset",
                    answered.Employee.Id,
                    new { answered.Employee.SignInName, removed.Authenticator, removed.Passkeys }),
                CancellationToken.None);
        }

        return outcome.Result;
    }

    private async Task<ResetOutcome> ResetAsync(ResetEmployeeSecondFactorCommand command, CancellationToken cancellationToken)
    {
        if (await reader.FindAsync(command.Company, command.Employee, cancellationToken) is not { } current)
        {
            return new ResetOutcome(new EmployeeNotFound(), null);
        }

        if (!current.IsActive || await accounts.ResetSecondFactorAsync(command.Company, current.User, cancellationToken) is not { } removed)
        {
            return new ResetOutcome(new EmployeeInactive(), null);
        }

        return new ResetOutcome(new EmployeeAnswered(await reader.RequireAsync(command.Company, current.Id, cancellationToken)), removed);
    }

    private sealed record ResetOutcome(EmployeeResult Result, SecondFactorRemoval? Removed);
}
