using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

public sealed class AuthenticatorEnrollment(
    AccountsDbContext db,
    UserManager<AttendanceUser> users,
    IUserStore<AttendanceUser> store,
    TimeProvider clock)
{
    public const string Issuer = "Attendance";
    public const int RecoveryCodeCount = 10;
    internal const string PendingKeyToken = "PendingAuthenticatorKey";

    public async Task<PendingAuthenticator> StartAsync(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var key = Totp.NewKey();
        await users.SetAuthenticationTokenAsync(user, TotpReplay.StateProvider, PendingKeyToken, key);
        return new PendingAuthenticator(Base32.Grouped(key), Totp.AuthenticatorUri(Issuer, user.UserName ?? string.Empty, key));
    }

    public async Task<IReadOnlyList<string>?> CompleteAsync(Guid userId, string? code, CancellationToken cancellationToken)
    {
        IReadOnlyList<string>? recoveryCodes = null;
        var enabled = await db.InTransactionAsync(async _ =>
        {
            var user = await users.FindByIdAsync(userId.ToString());
            var pending = user is null ? null : await users.GetAuthenticationTokenAsync(user, TotpReplay.StateProvider, PendingKeyToken);
            if (user is null || pending is null || !Totp.TryMatch(pending, code, clock.GetUtcNow(), out var step))
            {
                return false;
            }

            await ((IUserAuthenticatorKeyStore<AttendanceUser>)store).SetAuthenticatorKeyAsync(user, pending, cancellationToken);
            if (!(await users.RemoveAuthenticationTokenAsync(user, TotpReplay.StateProvider, PendingKeyToken)).Succeeded
                || !(await TotpReplay.RecordAsync(users, user, step)).Succeeded
                || !(await users.SetTwoFactorEnabledAsync(user, enabled: true)).Succeeded
                || await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount) is not { } codes)
            {
                return false;
            }

            recoveryCodes = [.. codes];
            return true;
        }, cancellationToken);
        return enabled ? recoveryCodes : null;
    }
}
