using System.Globalization;
using System.Security.Claims;
using Attendance.Domain.Identity;

namespace Attendance.Api.Auth;

public static class SessionFacts
{
    public static bool MfaRequired(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return user.HasClaim(AuthClaims.MfaRequired, AuthClaims.True);
    }

    public static bool MfaPerformed(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return user.HasClaim(AuthClaims.AuthenticationMethod, AuthClaims.Mfa);
    }

    public static bool MfaSatisfied(ClaimsPrincipal user) => !MfaRequired(user) || MfaPerformed(user);

    public static DateTimeOffset? SignedInAt(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return long.TryParse(user.FindFirst(AuthClaims.AuthenticatedAt)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
    }

    public static bool SignedInWithin(ClaimsPrincipal user, TimeSpan window, DateTimeOffset now) =>
        SignedInAt(user) is { } signedInAt && now - signedInAt <= window && signedInAt <= now;

    public static UserId User(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new UserId(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("The session has no user.")));
    }

    public static Guid? Company(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return Guid.TryParse(user.FindFirst(AuthClaims.Tenant)?.Value, out var company) ? company : null;
    }
}
