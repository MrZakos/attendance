using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class PasskeyTests(AppHostFixture fixture)
{
    private const string WrongGuess = "Wrong-Guess-0000";

    [Fact]
    public async Task AdminWithOnlyAPasskeySignsInWithItAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (company, _) = await People.NewCompanyAsync(platform, cancellationToken);
        var admin = await People.AddAdminAsync(platform, company, "passkey.admin", cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(admin.SignInName, admin.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(admin.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
        using var passkey = new SoftwarePasskey();

        await browser.AddPasskeyAsync(passkey, cancellationToken);

        (await browser.SessionAsync(cancellationToken)).GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();
        using var elsewhere = fixture.NewBrowser();
        (await elsewhere.SignInAsync(admin.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Passkey);
        (await elsewhere.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        (await elsewhere.PasskeySignInAsync(passkey, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        (await elsewhere.SessionAsync(cancellationToken)).GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();
        (await elsewhere.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var again = fixture.NewBrowser();
        (await again.PasskeySignInAsync(passkey, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        using var lastFactor = await again.SendAsync(HttpMethod.Delete, $"/auth/passkeys/{passkey.CredentialId}", null, cancellationToken);
        lastFactor.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(lastFactor, cancellationToken)).ShouldBe("last-second-factor");
    }

    [Fact]
    public async Task RequestOptionsNameNoAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var anonymous = fixture.NewBrowser();

        using var response = await anonymous.PostAsync("/auth/passkey/request-options", null, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        (!options.TryGetProperty("allowCredentials", out var allowed) || allowed.GetArrayLength() == 0).ShouldBeTrue();
        options.GetProperty("userVerification").GetString().ShouldBe("required");
    }

    [Fact]
    public async Task AnAssertionWorksOnceEvenWithASavedChallengeCookie()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var passkey = new SoftwarePasskey(countsSignatures: false);
        await company.Admin.AddPasskeyAsync(passkey, cancellationToken);
        using var browser = fixture.NewBrowser();
        using var options = await browser.PostAsync("/auth/passkey/request-options", null, cancellationToken);
        var credential = JsonElement.Parse(passkey.Get(await options.Content.ReadFromJsonAsync<JsonElement>(cancellationToken), browser.Address));
        using var replay = fixture.NewBrowser();
        foreach (Cookie cookie in browser.Cookies.GetAllCookies())
        {
            replay.Cookies.Add(cookie);
        }

        using var first = await browser.PostAsync("/auth/sign-in/passkey", new { credential }, cancellationToken);
        using var replayed = await replay.PostAsync("/auth/sign-in/passkey", new { credential }, cancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        replayed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task APersonKeepsAtMostTenPasskeys()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        for (var added = 0; added < 10; added++)
        {
            using var passkey = new SoftwarePasskey();
            await company.Admin.AddPasskeyAsync(passkey, cancellationToken);
        }

        using var eleventh = await company.Admin.PostAsync("/auth/passkeys/creation-options", null, cancellationToken);

        eleventh.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(eleventh, cancellationToken)).ShouldBe("passkey-limit");
    }

    [Fact]
    public async Task OversizedSignInRequestsAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var anonymous = fixture.NewBrowser();

        using var response = await anonymous.PostAsync("/auth/sign-in/passkey", new { credential = new { padding = new string('a', 100_000) } }, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task PasskeysStillWorkWhilePasswordsAreLockedOut()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var passkey = new SoftwarePasskey();
        await company.Admin.AddPasskeyAsync(passkey, cancellationToken);
        using var guesser = fixture.NewBrowser();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await guesser.PostAsync("/auth/sign-in", new { signInName = company.AdminSignInName, password = WrongGuess }, cancellationToken);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var owner = fixture.NewBrowser();
        (await owner.PasskeySignInAsync(passkey, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
    }

    [Fact]
    public async Task UnknownPasskeyIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var registered = new SoftwarePasskey();
        await company.Admin.AddPasskeyAsync(registered, cancellationToken);
        using var stranger = new SoftwarePasskey();
        using var browser = fixture.NewBrowser();

        using var refused = await browser.PasskeySignInResponseAsync(stranger, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("invalid-credentials");
    }

    [Fact]
    public async Task RemovingAPasskeyNeedsARecentTwoStepSignIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "keyholder", cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        using var passkey = new SoftwarePasskey();
        await browser.AddPasskeyAsync(passkey, cancellationToken);
        using var passwordOnly = fixture.NewBrowser();
        (await passwordOnly.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);

        using var listed = await passwordOnly.GetAsync("/auth/passkeys", cancellationToken);
        (await listed.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("id").GetString().ShouldBe(passkey.CredentialId);
        using var refused = await passwordOnly.SendAsync(HttpMethod.Delete, $"/auth/passkeys/{passkey.CredentialId}", null, cancellationToken);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("reauthentication-required");

        using var fresh = fixture.NewBrowser();
        (await fresh.PasskeySignInAsync(passkey, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        using var removed = await fresh.SendAsync(HttpMethod.Delete, $"/auth/passkeys/{passkey.CredentialId}", null, cancellationToken);
        removed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fresh.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeTrue();
        (await passwordOnly.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        (await browser.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        using var later = fixture.NewBrowser();
        using var refusedNow = await later.PasskeySignInResponseAsync(passkey, cancellationToken);
        refusedNow.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
