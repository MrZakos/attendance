using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Api.Auth;

public static class SessionClaims
{
    public static Task CarryAcrossRefresh(SecurityStampRefreshingPrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.CurrentPrincipal is { } current && context.NewPrincipal?.Identity is ClaimsIdentity identity)
        {
            foreach (var claim in current.FindAll(claim => claim.Type is AuthClaims.AuthenticationMethod or AuthClaims.AuthenticatedAt))
            {
                identity.AddClaim(new Claim(claim.Type, claim.Value));
            }
        }

        return Task.CompletedTask;
    }
}
