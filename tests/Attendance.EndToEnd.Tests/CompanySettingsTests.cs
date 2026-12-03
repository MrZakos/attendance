using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class CompanySettingsTests(AppHostFixture fixture)
{
    private const string Settings = "/api/v1/company/settings";

    [Fact]
    public async Task PasswordOnlySessionOfAnAdminMustEnrolFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var code = $"p{Guid.NewGuid():N}"[..20];
        using var created = await platform.PostAsync("/api/v1/platform/tenants", new { name = "Pending", code }, cancellationToken);
        var company = (await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("id").GetGuid();
        var admin = await People.AddAdminAsync(platform, company, "admin", cancellationToken);
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(admin.SignInName, admin.Code, People.Password, cancellationToken);

        (await browser.SignInAsync(admin.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
        using var blocked = await browser.GetAsync(Settings, cancellationToken);

        blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await BrowserClient.ProblemCodeAsync(blocked, cancellationToken)).ShouldBe("mfa-required");
        await browser.EnrolAuthenticatorAsync(cancellationToken);
        (await browser.GetAsync(Settings, cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SettingsChangeOnlyWithTheCurrentVersion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var read = await company.Admin.GetAsync(Settings, cancellationToken);
        var etag = read.Headers.ETag!.Tag;
        var settings = await read.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        settings.GetProperty("missingClockOutLimitHours").GetDouble().ShouldBe(14);
        settings.GetProperty("requireEmployeeMfa").GetBoolean().ShouldBeFalse();

        using (var withoutVersion = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { retentionYears = 6 }, cancellationToken))
        {
            withoutVersion.StatusCode.ShouldBe((HttpStatusCode)428);
        }

        using (var changed = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { retentionYears = 6 }, cancellationToken, ifMatch: etag))
        {
            changed.StatusCode.ShouldBe(HttpStatusCode.OK);
            string.Equals(changed.Headers.ETag!.Tag, etag, StringComparison.Ordinal).ShouldBeFalse();
            (await changed.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("retentionYears").GetInt32().ShouldBe(6);
        }

        using var stale = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { retentionYears = 7 }, cancellationToken, ifMatch: etag);
        stale.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await BrowserClient.ProblemCodeAsync(stale, cancellationToken)).ShouldBe("stale-version");
    }

    [Fact]
    public async Task OutOfRangeSettingIsRejected()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var read = await company.Admin.GetAsync(Settings, cancellationToken);

        using var rejected = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { retentionYears = 2 }, cancellationToken, ifMatch: read.Headers.ETag!.Tag);
        using var huge = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { missingClockOutLimitHours = 1e20 }, cancellationToken, ifMatch: read.Headers.ETag!.Tag);

        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        huge.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await huge.Content.ReadAsStringAsync(cancellationToken));
        problem.RootElement.GetProperty("errors").EnumerateObject().Select(field => field.Name).ShouldBe(["missingClockOutLimitHours"]);
    }

    [Fact]
    public async Task EachAdminSeesOnlyTheirOwnCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var companyB = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        using var readA = await companyA.Admin.GetAsync(Settings, cancellationToken);
        using (var changeA = await companyA.Admin.SendAsync(HttpMethod.Patch, Settings, new { retentionYears = 9 }, cancellationToken, ifMatch: readA.Headers.ETag!.Tag))
        {
            changeA.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var readB = await companyB.Admin.GetAsync(Settings, cancellationToken);

        (await readB.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("retentionYears").GetInt32().ShouldBe(5);
    }

    [Fact]
    public async Task SessionKeepsItsSecondFactorAcrossRevalidation()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        (await company.Admin.GetAsync(Settings, cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);

        (await company.Admin.GetAsync(Settings, cancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
