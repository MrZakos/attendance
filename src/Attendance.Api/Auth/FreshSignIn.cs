using System.Security.Claims;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public sealed class FreshSignIn(
    UserManager<AttendanceUser> users,
    AttendanceSignInManager signIn,
    MfaPolicy mfa,
    IOptions<AuthSettings> settings,
    TimeProvider clock)
{
    public async Task<bool> AllowsAsync(ClaimsPrincipal principal) =>
        SessionFacts.MfaPerformed(principal) && IsRecent(principal) && await CurrentUserAsync(principal) is not null;

    public async Task<bool> AllowsEnrolmentAsync(ClaimsPrincipal principal) =>
        IsRecent(principal)
        && await CurrentUserAsync(principal) is { } user
        && (SessionFacts.MfaPerformed(principal) || !await mfa.HasSecondFactorAsync(user));

    private bool IsRecent(ClaimsPrincipal principal) =>
        SessionFacts.SignedInWithin(principal, settings.Value.FreshSignInWindow, clock.GetUtcNow());

    private async Task<AttendanceUser?> CurrentUserAsync(ClaimsPrincipal principal) =>
        await users.GetUserAsync(principal) is { } user
        && await signIn.ValidateSecurityStampAsync(user, principal.FindFirstValue(signIn.Options.ClaimsIdentity.SecurityStampClaimType))
            ? user
            : null;
}
