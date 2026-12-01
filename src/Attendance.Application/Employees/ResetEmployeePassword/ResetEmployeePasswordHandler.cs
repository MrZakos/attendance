using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Messaging;

namespace Attendance.Application.Employees.ResetEmployeePassword;

public sealed class ResetEmployeePasswordHandler(EmployeeReader reader, IAccountDirectory accounts, IAuditLog audit)
    : ICommandHandler<ResetEmployeePasswordCommand, EmployeeResult>
{
    public async Task<EmployeeResult> HandleAsync(ResetEmployeePasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var outcome = await accounts.UnderCompanyLockAsync(command.Company, token => ResetAsync(command, token), cancellationToken);
        if (outcome.Result is EmployeePasswordReset reset)
        {
            await audit.WriteAsync(
                command.Company,
                EmployeeAudit.Entry(
                    command.Admin,
                    "employee.password-reset",
                    reset.Employee,
                    new { reset.SignInName, outcome.WasActivated, reset.ActivationCode.ExpiresAt }),
                CancellationToken.None);
        }

        return outcome.Result;
    }

    private async Task<ResetOutcome> ResetAsync(ResetEmployeePasswordCommand command, CancellationToken cancellationToken)
    {
        if (await reader.FindAsync(command.Company, command.Employee, cancellationToken) is not { } current)
        {
            return new ResetOutcome(new EmployeeNotFound(), WasActivated: false);
        }

        if (!current.IsActive || await accounts.ResetPasswordAsync(command.Company, current.User, cancellationToken) is not { } code)
        {
            return new ResetOutcome(new EmployeeInactive(), WasActivated: false);
        }

        return new ResetOutcome(new EmployeePasswordReset(current.Id, current.SignInName, code), current.Activated);
    }

    private sealed record ResetOutcome(EmployeeResult Result, bool WasActivated);
}
