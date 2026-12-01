using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;

namespace Attendance.Api.Auth;

public sealed partial class AuthAudit(IAuditLog audit, TimeProvider clock, ILogger<AuthAudit> logger)
{
    private const string NoCompanyCode = "none";

    public Task RecordAsync(SignInStep step, string attempt, string? typedSignInName) => step switch
    {
        SignedIn { SecondFactorPending: true } signedIn => RecordAsync(signedIn.User, "auth.signed-in-to-enrol"),
        SignedIn signedIn => RecordAsync(signedIn.User, "auth.signed-in"),
        CredentialsRejected { User: { } user } => RecordFailureAsync(user, "auth.sign-in-failed"),
        CredentialsRejected => UnknownAccount(attempt, typedSignInName),
        AccountInactive inactive => RecordAsync(inactive.User, "auth.sign-in-refused"),
        CompanySuspended suspended => RecordAsync(suspended.User, "auth.sign-in-refused"),
        AuthenticatorCodeNeeded or PasskeyNeeded => Task.CompletedTask,
    };

    public Task RecordActivationFailureAsync(AttendanceUser? user, string? typedSignInName) =>
        user is null ? UnknownAccount("activation", typedSignInName) : RecordFailureAsync(user, "auth.activation-failed");

    public Task RecordAsync(AttendanceUser user, string action)
    {
        ArgumentNullException.ThrowIfNull(user);

        return WriteAsync(user, action, new { SignInName = user.UserName });
    }

    private Task RecordFailureAsync(AttendanceUser user, string action) =>
        WriteAsync(user, action, new { SignInName = user.UserName, LockedOut = user.LockoutEnd > clock.GetUtcNow() });

    private Task WriteAsync(AttendanceUser user, string action, object data)
    {
        var account = new UserId(user.Id);
        var entry = new AuditEntry(
            user.TenantId is null ? AuditActors.Operator(account) : AuditActors.User(account),
            action,
            AuditActors.Account(account),
            JsonSerializer.Serialize(data));
        return user.TenantId is { } company
            ? audit.WriteAsync(new TenantId(company), entry, CancellationToken.None)
            : audit.WritePlatformAsync(entry, CancellationToken.None);
    }

    private Task UnknownAccount(string attempt, string? typedSignInName)
    {
        LogUnknownAccount(logger, attempt, SignInName.TryParse(typedSignInName, out var name) ? name.CompanyCode : NoCompanyCode);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 4001, Level = LogLevel.Information, Message = "Refused {Attempt} for no known account; company code {CompanyCode}")]
    private static partial void LogUnknownAccount(ILogger logger, string attempt, string companyCode);
}
