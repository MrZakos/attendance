using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

internal static class SecondFactorTokens
{
    public static readonly Expression<Func<IdentityUserToken<Guid>, bool>> AuthenticatorKey = token =>
        token.LoginProvider == AttendanceUserStore.IdentityTokenProvider && token.Name == AttendanceUserStore.AuthenticatorKeyToken;

    public static readonly Expression<Func<IdentityUserToken<Guid>, bool>> RecoveryCodesOrPendingKey = token =>
        (token.LoginProvider == AttendanceUserStore.IdentityTokenProvider && token.Name == AttendanceUserStore.RecoveryCodesToken)
        || (token.LoginProvider == TotpReplay.StateProvider && token.Name == AuthenticatorEnrollment.PendingKeyToken);
}
