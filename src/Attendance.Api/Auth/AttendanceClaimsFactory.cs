using System.Globalization;
using System.Security.Claims;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public sealed class AttendanceClaimsFactory(
    UserManager<AttendanceUser> users,
    RoleManager<AttendanceRole> roles,
    IOptions<IdentityOptions> options,
    MfaPolicy mfa) : UserClaimsPrincipalFactory<AttendanceUser, AttendanceRole>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var identity = await base.GenerateClaimsAsync(user);
        if (user.TenantId is { } company)
        {
            identity.AddClaim(new Claim(AuthClaims.Tenant, company.ToString("D", CultureInfo.InvariantCulture)));
        }

        identity.AddClaim(new Claim(AuthClaims.MfaRequired, await mfa.IsRequiredAsync(user) ? AuthClaims.True : AuthClaims.False));
        return identity;
    }
}
