using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Attendance.Infrastructure.Accounts;

public sealed class AttendanceUserStore(AccountsDbContext context, IPasswordHasher<AttendanceUser> hasher, IdentityErrorDescriber? describer = null)
    : UserStore<
        AttendanceUser,
        AttendanceRole,
        AccountsDbContext,
        Guid,
        IdentityUserClaim<Guid>,
        IdentityUserRole<Guid>,
        IdentityUserLogin<Guid>,
        IdentityUserToken<Guid>,
        IdentityRoleClaim<Guid>,
        IdentityUserPasskey<Guid>>(context, describer)
{
    internal const string IdentityTokenProvider = "[AspNetUserStore]";
    internal const string AuthenticatorKeyToken = "AuthenticatorKey";
    internal const string RecoveryCodesToken = "RecoveryCodes";

    public override Task ReplaceCodesAsync(AttendanceUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recoveryCodes);

        return base.ReplaceCodesAsync(user, [.. recoveryCodes.Select(code => hasher.HashPassword(user, RecoveryCodes.Normalize(code)))], cancellationToken);
    }

    public override async Task<bool> RedeemCodeAsync(AttendanceUser user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);

        var typed = RecoveryCodes.Normalize(code);
        if (typed.Length is 0 or > RecoveryCodes.LongestAccepted)
        {
            return false;
        }

        var stored = (await GetTokenAsync(user, IdentityTokenProvider, RecoveryCodesToken, cancellationToken) ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries);
        var match = Array.FindIndex(stored, hash => hasher.VerifyHashedPassword(user, hash, typed) != PasswordVerificationResult.Failed);
        if (match < 0)
        {
            return false;
        }

        await base.ReplaceCodesAsync(user, stored.Where((_, index) => index != match), cancellationToken);
        return true;
    }
}
