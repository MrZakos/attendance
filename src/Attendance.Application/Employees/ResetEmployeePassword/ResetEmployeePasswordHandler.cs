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

        var removedPasskeys = 0;
        var outcome = await accounts.UnderCompanyLockAsync(
            command.Company,
            async token =>
            {
                var attempt = await ResetAsync(command, token);
                removedPasskeys = Math.Max(removedPasskeys, attempt.Passkeys);
                return attempt;
            },
            cancellationToken);
        if (outcome.Result is EmployeePasswordReset reset)
        {
            await audit.WriteAsync(
                command.Company,
                EmployeeAudit.Entry(
                    command.Admin,
                    "employee.password-reset",
                    reset.Employee,
                    new { reset.SignInName, outcome.WasActivated, Passkeys = removedPasskeys, reset.ActivationCode.ExpiresAt }),
                CancellationToken.None);
        }

        return outcome.Result;
    }

    private async Task<ResetOutcome> ResetAsync(ResetEmployeePasswordCommand command, CancellationToken cancellationToken)
    {
        if (await reader.FindAsync(command.Company, command.Employee, cancellationToken) is not { } current)
        {
            return new ResetOutcome(new EmployeeNotFound(), WasActivated: false, Passkeys: 0);
        }

        if (!current.IsActive || await accounts.ResetPasswordAsync(command.Company, current.User, cancellationToken) is not { } issued)
        {
            return new ResetOutcome(new EmployeeInactive(), WasActivated: false, Passkeys: 0);
        }

        return new ResetOutcome(new EmployeePasswordReset(current.Id, current.SignInName, issued.ActivationCode), current.Activated, issued.Passkeys);
    }

    private sealed record ResetOutcome(EmployeeResult Result, bool WasActivated, int Passkeys);
}
