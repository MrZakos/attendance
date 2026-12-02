using System.Net;

namespace Attendance.EndToEnd.Tests;

public sealed class PlatformTests(AppHostFixture fixture)
{
    [Fact]
    public async Task OperatorAddsNoSecondAdminOnceTheFirstIsActivated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var platform = await fixture.OperatorAsync(cancellationToken);

        using var response = await platform.PostAsync(
            $"/api/v1/platform/tenants/{company.Id.Value}/admins",
            new { localName = "second", displayName = "Second Admin" },
            cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("company-has-admin");
    }

    [Fact]
    public async Task NewAdminInvitationCancelsThePendingOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (company, _) = await People.NewCompanyAsync(platform, cancellationToken);
        var cancelled = await People.AddAdminAsync(platform, company, "first", cancellationToken);
        var invited = await People.AddAdminAsync(platform, company, "second", cancellationToken);
        using var browser = fixture.NewBrowser();

        using (var refused = await browser.PostAsync(
            "/auth/activate",
            new { signInName = cancelled.SignInName, code = cancelled.Code, password = People.Password },
            cancellationToken))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("activation-code-invalid");
        }

        await browser.ActivateAsync(invited.SignInName, invited.Code, People.Password, cancellationToken);
        using var again = await platform.PostAsync(
            $"/api/v1/platform/tenants/{company}/admins",
            new { localName = "first", displayName = "First Again" },
            cancellationToken);

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(again, cancellationToken)).ShouldBe("company-has-admin");
    }

    [Fact]
    public async Task CompanyCodeIsUnique()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var platform = await fixture.OperatorAsync(cancellationToken);

        using var response = await platform.PostAsync("/api/v1/platform/tenants", new { name = "Copy", code = company.Code }, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("company-code-taken");
    }

    [Fact]
    public async Task SuspendedCompanyCannotSignInAndItsSessionsEnd()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var platform = await fixture.OperatorAsync(cancellationToken);
        (await company.Admin.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using (var suspended = await platform.PostAsync($"/api/v1/platform/tenants/{company.Id.Value}/suspend", null, cancellationToken))
        {
            suspended.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        (await company.Admin.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var fresh = fixture.NewBrowser();
        using (var refused = await fresh.PostAsync("/auth/sign-in", new { signInName = company.AdminSignInName, password = People.Password }, cancellationToken))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("company-suspended");
        }

        using (var wrongPassword = await fresh.PostAsync("/auth/sign-in", new { signInName = company.AdminSignInName, password = "Wrong-Password-Entirely-1" }, cancellationToken))
        {
            (await BrowserClient.ProblemCodeAsync(wrongPassword, cancellationToken)).ShouldBe("invalid-credentials");
        }

        using (var resumed = await platform.PostAsync($"/api/v1/platform/tenants/{company.Id.Value}/resume", null, cancellationToken))
        {
            resumed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await fresh.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
    }

    [Fact]
    public async Task OperatorAndCompanyAdminStayInTheirOwnAreas()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var platform = await fixture.OperatorAsync(cancellationToken);
        using var anonymous = fixture.NewBrowser();

        (await platform.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using (var adminToPlatform = await company.Admin.PostAsync("/api/v1/platform/tenants", new { name = "X", code = "xyz-company" }, cancellationToken))
        {
            adminToPlatform.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await anonymous.GetAsync("/api/v1/company/settings", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task OperatorListsEveryCompanyWithItsStatusAndZone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (active, activeCode) = await People.NewCompanyAsync(platform, "Listed Active AG", cancellationToken);
        var (suspended, suspendedCode) = await People.NewCompanyAsync(platform, "Listed Suspended AG", cancellationToken);
        using (var suspend = await platform.PostAsync($"/api/v1/platform/tenants/{suspended}/suspend", null, cancellationToken))
        {
            suspend.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var response = await platform.GetAsync("/api/v1/platform/tenants", cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listed = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(cancellationToken)).EnumerateArray()
            .ToDictionary(company => company.GetProperty("id").GetGuid(), company => company);

        listed[active].GetProperty("code").GetString().ShouldBe(activeCode);
        listed[active].GetProperty("name").GetString().ShouldBe("Listed Active AG");
        listed[active].GetProperty("status").GetString().ShouldBe("Active");
        listed[active].GetProperty("timeZoneId").GetString().ShouldBe("Europe/Zurich");
        listed[suspended].GetProperty("code").GetString().ShouldBe(suspendedCode);
        listed[suspended].GetProperty("status").GetString().ShouldBe("Suspended");
    }

    [Fact]
    public async Task OnlyTheOperatorListsCompanies()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var anonymous = fixture.NewBrowser();

        (await company.Admin.GetAsync("/api/v1/platform/tenants", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await anonymous.GetAsync("/api/v1/platform/tenants", cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreatingACompanyIsAuditedOnBothSides()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        var companyEvents = await fixture.QueryAsync(
            "SELECT [Action] FROM [AuditEvents] WHERE [TenantId] = @company ORDER BY [At];",
            cancellationToken,
            new Microsoft.Data.SqlClient.SqlParameter("@company", company.Id.Value));
        var platformEvents = await fixture.QueryAsync(
            "SELECT COUNT(*) FROM [PlatformAuditEvents] WHERE [Action] = N'company.created' AND [Data] LIKE @code;",
            cancellationToken,
            new Microsoft.Data.SqlClient.SqlParameter("@code", $"%{company.Code}%"));

        var actions = companyEvents.Select(row => (string)row[0]).ToHashSet(StringComparer.Ordinal);
        foreach (var expected in new[] { "company.created", "company.admin-added", "auth.activated", "auth.authenticator-enabled" })
        {
            actions.Contains(expected).ShouldBeTrue(expected);
        }
        ((int)platformEvents.ShouldHaveSingleItem()[0]).ShouldBe(1);
    }

    [Fact]
    public async Task SessionTellsWhoIsSignedIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        var session = await company.Admin.SessionAsync(cancellationToken);

        session.GetProperty("signedIn").GetBoolean().ShouldBeTrue();
        session.GetProperty("company").GetGuid().ShouldBe(company.Id.Value);
        session.GetProperty("mfaRequired").GetBoolean().ShouldBeTrue();
        session.GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue();
        session.GetProperty("roles").EnumerateArray().Select(role => role.GetString()).ShouldBe(["CompanyAdmin"]);
    }
}
