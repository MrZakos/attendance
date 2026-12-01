using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public sealed class SessionStarter(
    IAuthenticationSchemeProvider schemes,
    IOptionsMonitor<CookieAuthenticationOptions> cookies,
    ILoggerFactory loggers,
    UrlEncoder encoder)
{
    public async Task StartAsync(HttpContext context, ClaimsPrincipal principal, AuthenticationProperties properties)
    {
        ArgumentNullException.ThrowIfNull(context);

        if ((await context.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Succeeded)
        {
            await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        }

        var scheme = await schemes.GetSchemeAsync(IdentityConstants.ApplicationScheme)
            ?? throw new InvalidOperationException("The session scheme is not registered.");
        var handler = new CookieAuthenticationHandler(cookies, loggers, encoder);
        await handler.InitializeAsync(scheme, context);
        await handler.SignInAsync(principal, properties);
    }
}
