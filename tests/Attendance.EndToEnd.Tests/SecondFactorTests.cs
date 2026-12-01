using System.Diagnostics;
using System.Net;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

public sealed class SecondFactorTests(AppHostFixture fixture)
{
    [Theory]
    [InlineData("/auth/mfa/authenticator", false)]
    [InlineData("/auth/passkeys/creation-options", false)]
    [InlineData("/auth/mfa/recovery-codes", true)]
    public async Task AFactorChangeNeedsTheCurrentSecurityStamp(string path, bool withAuthenticator)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "stale", cancellationToken);
        if (withAuthenticator)
        {
            await employee.Browser.EnrolAuthenticatorAsync(cancellationToken);
        }

        var issued = Stopwatch.GetTimestamp();
        await fixture.ExecuteAsync(
            "UPDATE [AspNetUsers] SET [SecurityStamp] = CONVERT(nvarchar(36), NEWID()) WHERE [UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", employee.SignInName));
        var quick = Stopwatch.GetElapsedTime(issued) < BrowserClient.WellWithinTheStampInterval;

        using var refused = await employee.Browser.PostAsync(path, null, cancellationToken);

        await BrowserClient.ShouldRefuseAStaleSessionAsync(refused, quick, path, cancellationToken);
    }

    [Fact]
    public async Task AnAuthenticatorCodeWorksOnlyOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var code = company.Admin.CurrentCode(1);

        using var first = fixture.NewBrowser();
        (await first.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
        using (var accepted = await first.PostAsync("/auth/sign-in/authenticator", new { code }, cancellationToken))
        {
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var second = fixture.NewBrowser();
        (await second.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
        using var replayed = await second.PostAsync("/auth/sign-in/authenticator", new { code }, cancellationToken);

        replayed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await second.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task RecoveryCodesAreHashedAndEachWorksOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var recoveryCode = company.Admin.RecoveryCodes[0];

        var stored = await fixture.QueryAsync(
            """
            SELECT t.[Value] FROM [AspNetUserTokens] t JOIN [AspNetUsers] u ON u.[Id] = t.[UserId]
            WHERE u.[UserName] = @name AND t.[Name] = N'RecoveryCodes';
            """,
            cancellationToken,
            new SqlParameter("@name", company.AdminSignInName));
        ((string)stored.ShouldHaveSingleItem()[0]).ShouldNotContain(recoveryCode.Replace("-", string.Empty, StringComparison.Ordinal));

        using var first = fixture.NewBrowser();
        await first.SignInAsync(company.AdminSignInName, People.Password, cancellationToken);
        using (var accepted = await first.PostAsync("/auth/sign-in/recovery-code", new { code = recoveryCode }, cancellationToken))
        {
            accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await first.SessionAsync(cancellationToken)).GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();
        using var second = fixture.NewBrowser();
        await second.SignInAsync(company.AdminSignInName, People.Password, cancellationToken);
        using var reused = await second.PostAsync("/auth/sign-in/recovery-code", new { code = recoveryCode }, cancellationToken);

        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var third = fixture.NewBrowser();
        await third.SignInAsync(company.AdminSignInName, People.Password, cancellationToken);
        using var next = await third.PostAsync("/auth/sign-in/recovery-code", new { code = company.Admin.RecoveryCodes[1] }, cancellationToken);
        next.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CorrectPasswordDoesNotClearFailedCodesBeforeTheSecondStep()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var browser = fixture.NewBrowser();

        for (var round = 0; round < 2; round++)
        {
            (await browser.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var wrong = await browser.PostAsync("/auth/sign-in/authenticator", new { code = "000000" }, cancellationToken);
                wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
        }

        var locked = await fixture.QueryAsync(
            "SELECT CASE WHEN [LockoutEnd] > SYSDATETIMEOFFSET() THEN 1 ELSE 0 END FROM [AspNetUsers] WHERE [UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", company.AdminSignInName));
        ((int)locked.ShouldHaveSingleItem()[0]).ShouldBe(1);
    }

    [Fact]
    public async Task TheSameCodeSentTwiceAtOnceSignsInOnlyOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var first = fixture.NewBrowser();
        (await first.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
        using var second = fixture.NewBrowser();
        foreach (Cookie cookie in first.Cookies.GetAllCookies())
        {
            second.Cookies.Add(cookie);
        }

        var code = company.Admin.CurrentCode(1);
        var answers = await Task.WhenAll(
            first.PostAsync("/auth/sign-in/authenticator", new { code }, cancellationToken),
            second.PostAsync("/auth/sign-in/authenticator", new { code }, cancellationToken));
        var accepted = answers.Count(answer => answer.StatusCode == HttpStatusCode.OK);
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        accepted.ShouldBe(1);
    }

    [Fact]
    public async Task WrongRecoveryCodesCountTowardsLockout()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.SignInAsync(company.AdminSignInName, People.Password, cancellationToken);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await browser.PostAsync("/auth/sign-in/recovery-code", new { code = "AAAAA-BBBBB" }, cancellationToken);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var locked = await fixture.QueryAsync(
            "SELECT CASE WHEN [LockoutEnd] > SYSDATETIMEOFFSET() THEN 1 ELSE 0 END FROM [AspNetUsers] WHERE [UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", company.AdminSignInName));
        ((int)locked.ShouldHaveSingleItem()[0]).ShouldBe(1);
    }

    [Fact]
    public async Task NewRecoveryCodesNeedARecentTwoStepSignIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var renewed = await company.Admin.PostAsync("/auth/mfa/recovery-codes", null, cancellationToken);
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var employee = await People.ActiveEmployeeAsync(fixture, company, "mia", cancellationToken);
        await employee.SignInAsync($"mia@{company.Code}", People.Password, cancellationToken);
        using var passwordOnly = await employee.PostAsync("/auth/mfa/recovery-codes", null, cancellationToken);
        passwordOnly.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await BrowserClient.ProblemCodeAsync(passwordOnly, cancellationToken)).ShouldBe("reauthentication-required");
    }
}
