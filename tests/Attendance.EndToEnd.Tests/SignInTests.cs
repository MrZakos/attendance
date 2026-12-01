using System.Net;

namespace Attendance.EndToEnd.Tests;

public sealed class SignInTests(AppHostFixture fixture)
{
    private const string WrongPassword = "Definitely-Not-It-2026";

    [Fact]
    public async Task UnknownNameWrongPasswordAndLockedAccountLookTheSame()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "lena", cancellationToken);
        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        }

        using var browser = fixture.NewBrowser();
        var unknown = await AttemptAsync(browser, $"nobody@{company.Code}", People.Password, cancellationToken);
        var wrong = await AttemptAsync(browser, employee.SignInName, WrongPassword, cancellationToken);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await AttemptAsync(browser, employee.SignInName, WrongPassword, cancellationToken);
        }

        var lockedWithTheRightPassword = await AttemptAsync(browser, employee.SignInName, People.Password, cancellationToken);

        unknown.ShouldBe((HttpStatusCode.Unauthorized, "invalid-credentials"));
        wrong.ShouldBe(unknown);
        lockedWithTheRightPassword.ShouldBe(unknown);
    }

    [Fact]
    public async Task EmployeeSignsInWithoutASecondFactorUntilTheCompanyRequiresOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var employee = await People.ActiveEmployeeAsync(fixture, company, "noah", cancellationToken);
        (await employee.SignInAsync($"noah@{company.Code}", People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        (await employee.SessionAsync(cancellationToken)).GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();

        using var read = await company.Admin.GetAsync("/api/v1/company/settings", cancellationToken);
        using (var change = await company.Admin.SendAsync(HttpMethod.Patch, "/api/v1/company/settings", new { requireEmployeeMfa = true }, cancellationToken, ifMatch: read.Headers.ETag!.Tag))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        var session = await employee.SessionAsync(cancellationToken);

        session.GetProperty("mfaRequired").GetBoolean().ShouldBeTrue();
        session.GetProperty("mfaSatisfied").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task UserWithAnAuthenticatorGetsNoSessionFromThePasswordAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var browser = fixture.NewBrowser();

        (await browser.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);

        (await browser.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        using var enrol = await browser.PostAsync("/auth/mfa/authenticator", null, cancellationToken);
        enrol.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<(HttpStatusCode Status, string? Code)> AttemptAsync(
        BrowserClient browser,
        string signInName,
        string password,
        CancellationToken cancellationToken)
    {
        using var response = await browser.PostAsync("/auth/sign-in", new { signInName, password }, cancellationToken);
        return (response.StatusCode, await BrowserClient.ProblemCodeAsync(response, cancellationToken));
    }
}
