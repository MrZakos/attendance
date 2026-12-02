using System.Net;

namespace Attendance.EndToEnd.Tests;

public sealed class SessionTests(AppHostFixture fixture)
{
    [Fact]
    public async Task SignOutEndsTheSessionEvenForACopiedCookie()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var copy = fixture.NewBrowser();
        copy.UseSessionCookie(company.Admin.SessionCookie());
        (await copy.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (var signedOut = await company.Admin.PostAsync("/auth/sign-out", null, cancellationToken))
        {
            signedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await copy.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SigningInEndsTheSessionTheBrowserAlreadyCarried()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "shared.pc", cancellationToken);
        using var sharedComputer = fixture.NewBrowser();
        await sharedComputer.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        (await sharedComputer.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        var planted = sharedComputer.SessionCookie();
        using var copy = fixture.NewBrowser();
        copy.UseSessionCookie(planted);

        (await sharedComputer.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
        using (var secondStep = await sharedComputer.PostAsync("/auth/sign-in/authenticator", new { code = company.Admin.CurrentCode(1) }, cancellationToken))
        {
            secondStep.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        string.Equals(sharedComputer.SessionCookie(), planted, StringComparison.Ordinal).ShouldBeFalse();
        (await sharedComputer.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await copy.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task EnrollingAnAuthenticatorStartsANewSession()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "enrols", cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        var before = browser.SessionCookie();
        using var copy = fixture.NewBrowser();
        copy.UseSessionCookie(before);

        await browser.EnrolAuthenticatorAsync(cancellationToken);

        string.Equals(browser.SessionCookie(), before, StringComparison.Ordinal).ShouldBeFalse();
        var session = await browser.SessionAsync(cancellationToken);
        session.GetProperty("mfaEnrolled").GetBoolean().ShouldBeTrue();
        session.GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();
        (await copy.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task TheSessionDescribesThePersonTheirCompanyAndTheirSecondFactor()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, "Session AG", cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "describes", cancellationToken);
        using var anonymous = fixture.NewBrowser();
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);

        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        var signedIn = await browser.SessionAsync(cancellationToken);
        await browser.EnrolAuthenticatorAsync(cancellationToken);
        var enrolled = await browser.SessionAsync(cancellationToken);
        var nobody = await anonymous.SessionAsync(cancellationToken);

        signedIn.GetProperty("companyName").GetString().ShouldBe("Session AG");
        signedIn.GetProperty("timeZone").GetString().ShouldBe("Europe/Zurich");
        signedIn.GetProperty("signedInAt").GetDateTimeOffset().ShouldBeInRange(before, DateTimeOffset.UtcNow.AddSeconds(5));
        signedIn.GetProperty("authenticatorEnabled").GetBoolean().ShouldBeFalse();
        signedIn.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(0);
        enrolled.GetProperty("authenticatorEnabled").GetBoolean().ShouldBeTrue();
        enrolled.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(browser.RecoveryCodes.Count);
        browser.RecoveryCodes.Count.ShouldBeGreaterThan(0);
        nobody.GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        nobody.GetProperty("companyName").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        nobody.GetProperty("signedInAt").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        nobody.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task StateChangingCallsNeedTheAntiforgeryHeader()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var anonymous = fixture.NewBrowser();

        using var signIn = await anonymous.SendAsync(
            HttpMethod.Post,
            "/auth/sign-in",
            new { signInName = company.AdminSignInName, password = People.Password },
            cancellationToken,
            withAntiforgery: false);
        using var signOut = await company.Admin.SendAsync(HttpMethod.Post, "/auth/sign-out", null, cancellationToken, withAntiforgery: false);

        signIn.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BrowserClient.ProblemCodeAsync(signIn, cancellationToken)).ShouldBe("antiforgery-invalid");
        signOut.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await company.Admin.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SessionCookieIsHttpOnlyAndStrict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.SignInAsync(company.AdminSignInName, People.Password, cancellationToken);

        using var response = await browser.PostAsync("/auth/sign-in/authenticator", new { code = company.Admin.CurrentCode(1) }, cancellationToken);

        var setCookie = response.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith("attendance=", StringComparison.Ordinal));
        setCookie.ShouldContain("httponly", Case.Insensitive);
        setCookie.ShouldContain("samesite=strict", Case.Insensitive);
        setCookie.ShouldContain("path=/", Case.Insensitive);
    }
}
