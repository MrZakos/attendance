namespace Attendance.Api.Auth;

public static class AuthCookies
{
    public const string Session = "attendance";
    public const string Antiforgery = "attendance-af";
    public const string TwoFactor = "attendance-2fa";
    public const string HostPrefix = "__Host-";

    public static void Harden(CookieBuilder cookie, string name, bool development)
    {
        ArgumentNullException.ThrowIfNull(cookie);

        cookie.Name = development ? name : HostPrefix + name;
        cookie.HttpOnly = true;
        cookie.SameSite = SameSiteMode.Strict;
        cookie.Path = "/";
        cookie.Domain = null;
        cookie.IsEssential = true;
        cookie.SecurePolicy = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    }
}
