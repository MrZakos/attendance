using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed partial class AuthAudit(IAuditLog audit, TimeProvider clock, ILogger<AuthAudit> logger)
{
    private const string NoCompanyCode = "none";

    public Task RecordAsync(SignInStep step, string attempt, string? typedSignInName, CancellationToken cancellationToken) => step switch
    {
        SignedIn { SecondFactorPending: true } signedIn => RecordAsync(signedIn.User, "auth.signed-in-to-enrol", cancellationToken),
        SignedIn signedIn => RecordAsync(signedIn.User, "auth.signed-in", cancellationToken),
        CredentialsRejected { User: { } user } => RecordFailureAsync(user, "auth.sign-in-failed", cancellationToken),
        CredentialsRejected => UnknownAccount(attempt, typedSignInName),
        AccountInactive inactive => RecordAsync(inactive.User, "auth.sign-in-refused", cancellationToken),
        CompanySuspended suspended => RecordAsync(suspended.User, "auth.sign-in-refused", cancellationToken),
        AuthenticatorCodeNeeded or PasskeyNeeded => Task.CompletedTask,
    };

    public Task RecordActivationFailureAsync(AttendanceUser? user, string? typedSignInName, CancellationToken cancellationToken) =>
        user is null ? UnknownAccount("activation", typedSignInName) : RecordFailureAsync(user, "auth.activation-failed", cancellationToken);

    public Task RecordAsync(AttendanceUser user, string action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        return WriteAsync(user, action, new { SignInName = user.UserName }, cancellationToken);
    }

    private Task RecordFailureAsync(AttendanceUser user, string action, CancellationToken cancellationToken) =>
        WriteAsync(user, action, new { SignInName = user.UserName, LockedOut = user.LockoutEnd > clock.GetUtcNow() }, cancellationToken);

    private Task WriteAsync(AttendanceUser user, string action, object data, CancellationToken cancellationToken)
    {
        var account = new UserId(user.Id);
        var entry = new AuditEntry(
            user.TenantId is null ? AuditActors.Operator(account) : AuditActors.User(account),
            action,
            AuditActors.Account(account),
            JsonSerializer.Serialize(data));
        return user.TenantId is { } company
            ? audit.WriteAsync(new TenantId(company), entry, cancellationToken)
            : audit.WritePlatformAsync(entry, cancellationToken);
    }

    private Task UnknownAccount(string attempt, string? typedSignInName)
    {
        LogUnknownAccount(logger, attempt, SignInName.TryParse(typedSignInName, out var name) ? name.CompanyCode : NoCompanyCode);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 4001, Level = LogLevel.Information, Message = "Refused {Attempt} for no known account; company code {CompanyCode}")]
    private static partial void LogUnknownAccount(ILogger logger, string attempt, string companyCode);
}
