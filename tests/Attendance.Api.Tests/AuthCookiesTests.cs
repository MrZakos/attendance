using Attendance.Api.Auth;
using Microsoft.AspNetCore.Http;

namespace Attendance.Api.Tests;

public sealed class AuthCookiesTests
{
    [Theory]
    [InlineData(AuthCookies.Session)]
    [InlineData(AuthCookies.Antiforgery)]
    [InlineData(AuthCookies.TwoFactor)]
    public void ProductionCookiesAreHostOnlySecureHttpOnlyAndStrict(string name)
    {
        var cookie = new CookieBuilder();

        AuthCookies.Harden(cookie, name, development: false);

        cookie.Name.ShouldBe($"__Host-{name}");
        cookie.SecurePolicy.ShouldBe(CookieSecurePolicy.Always);
        cookie.HttpOnly.ShouldBeTrue();
        cookie.SameSite.ShouldBe(SameSiteMode.Strict);
        cookie.Path.ShouldBe("/");
        cookie.Domain.ShouldBeNull();
    }

    [Fact]
    public void DevelopmentCookiesDropOnlyThePrefixAndTheForcedSecureFlag()
    {
        var cookie = new CookieBuilder();

        AuthCookies.Harden(cookie, AuthCookies.Session, development: true);

        cookie.Name.ShouldBe(AuthCookies.Session);
        cookie.SecurePolicy.ShouldBe(CookieSecurePolicy.SameAsRequest);
        cookie.HttpOnly.ShouldBeTrue();
        cookie.SameSite.ShouldBe(SameSiteMode.Strict);
    }
}
