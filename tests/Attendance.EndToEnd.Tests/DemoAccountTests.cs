using System.Net;
using System.Text.Json;
using Attendance.Infrastructure;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class DemoAccountTests(AppHostFixture fixture)
{
    private const string Actor = "system:demo-accounts";
    private readonly Dictionary<string, long> _usedSteps = new(StringComparer.Ordinal);

    [Fact]
    public async Task TheReadmeAccountsWorkAndComeBackAfterVisitorsBreakThem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await TheDocsListEveryValueAsync(cancellationToken);
        await using var services = DemoServices();
        var demo = services.GetRequiredService<DemoAccounts>();

        var resetCode = await BreakAsVisitorsWouldAsync(cancellationToken);
        await demo.EnsureAsync(cancellationToken);

        var signedIn = await SignInAllAsync(cancellationToken);
        using (var attempt = fixture.NewBrowser())
        {
            (await CodeAsync(
                attempt.PostAsync("/auth/activate", new { signInName = DemoCredentials.Manager.SignInName, code = resetCode, password = DemoCredentials.Manager.Password }, cancellationToken),
                HttpStatusCode.BadRequest)).ShouldBe("activation-code-invalid");
        }

        var before = await SnapshotAsync(cancellationToken);
        await demo.EnsureAsync(cancellationToken);
        (await SnapshotAsync(cancellationToken)).ShouldBe(before);
        await ShouldAnswerAsync(signedIn[1], HttpStatusCode.OK, cancellationToken);

        await demo.RetireAsync(cancellationToken);
        foreach (var person in DemoCredentials.All)
        {
            using var refused = fixture.NewBrowser();
            (await CodeAsync(refused.PostAsync("/auth/sign-in", new { signInName = person.SignInName, password = person.Password }, cancellationToken), HttpStatusCode.Forbidden))
                .ShouldBe("account-inactive", person.SignInName);
        }

        await ShouldAnswerAsync(signedIn[1], HttpStatusCode.Unauthorized, cancellationToken);
        await demo.EnsureAsync(cancellationToken);
        foreach (var browser in signedIn.Concat(await SignInAllAsync(cancellationToken)))
        {
            browser.Dispose();
        }
    }

    private async Task<string> BreakAsVisitorsWouldAsync(CancellationToken cancellationToken)
    {
        var signedIn = await SignInAllAsync(cancellationToken);
        var (platform, admin, employee) = (signedIn[0], signedIn[1], signedIn[3]);
        var company = new People.Company(DemoCredentials.CompanyId, DemoCredentials.CompanyCode, DemoCredentials.Admin.SignInName, admin);
        var managerId = await fixture.EmployeeIdAsync(DemoCredentials.Manager.SignInName, cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(DemoCredentials.Employee.SignInName, cancellationToken);

        var resetCode = (await AnsweredAsync(admin.PostAsync($"{Employees.Path}/{managerId}/activation-code", null, cancellationToken)))
            .GetProperty("activationCode").GetString()!;
        await AnsweredAsync(admin.PostAsync($"{Employees.Path}/{managerId}/second-factor/reset", null, cancellationToken));
        await employee.EnrolAuthenticatorAsync(cancellationToken);
        await AnsweredAsync(admin.PostAsync($"{Employees.Path}/{employeeId}/deactivate", null, cancellationToken));
        var team = DemoCredentials.TeamId.Value;
        await AnsweredAsync(Teams.SetManagersAsync(company, team, await Teams.VersionAsync(company, team, cancellationToken), [], cancellationToken));
        using (var settings = await admin.GetAsync("/api/v1/company/settings", cancellationToken))
        {
            await AnsweredAsync(admin.SendAsync(
                HttpMethod.Patch,
                "/api/v1/company/settings",
                new { requireEmployeeMfa = true },
                cancellationToken,
                ifMatch: settings.Headers.ETag!.Tag));
        }

        using (var suspended = await platform.PostAsync($"/api/v1/platform/tenants/{DemoCredentials.CompanyId.Value}/suspend", null, cancellationToken))
        {
            suspended.StatusCode.ShouldBe(HttpStatusCode.NoContent, await suspended.Content.ReadAsStringAsync(cancellationToken));
        }

        using var stranger = fixture.NewBrowser();
        for (var attempt = 0; attempt < AccountsRegistration.MaxFailedAccessAttempts; attempt++)
        {
            using var wrong = await stranger.PostAsync(
                "/auth/sign-in",
                new { signInName = DemoCredentials.Admin.SignInName, password = DemoCredentials.Admin.Password + attempt },
                cancellationToken);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        foreach (var browser in signedIn)
        {
            browser.Dispose();
        }

        return resetCode;
    }

    private async Task<BrowserClient[]> SignInAllAsync(CancellationToken cancellationToken)
    {
        var browsers = new List<BrowserClient>();
        foreach (var person in DemoCredentials.All)
        {
            browsers.Add(await SignInAsync(person, cancellationToken));
        }

        return [.. browsers];
    }

    private async Task<BrowserClient> SignInAsync(DemoUser person, CancellationToken cancellationToken)
    {
        var browser = fixture.NewBrowser();
        var next = await browser.SignInAsync(person.SignInName, person.Password, cancellationToken);
        if (person.AuthenticatorKey is not { } key)
        {
            next.ShouldBe(BrowserClient.SignedIn, person.SignInName);
            return browser;
        }

        next.ShouldBe(BrowserClient.Authenticator, person.SignInName);
        var code = Totp.Code(key, await UnusedStepAsync(person.SignInName, cancellationToken));
        using var step = await browser.PostAsync("/auth/sign-in/authenticator", new { code }, cancellationToken);
        step.StatusCode.ShouldBe(HttpStatusCode.OK, $"{person.SignInName}: {await step.Content.ReadAsStringAsync(cancellationToken)}");
        return browser;
    }

    private async Task<long> UnusedStepAsync(string signInName, CancellationToken cancellationToken)
    {
        var step = _usedSteps.TryGetValue(signInName, out var used)
            ? Math.Max(Totp.StepAt(DateTimeOffset.UtcNow), used + 1)
            : Totp.StepAt(DateTimeOffset.UtcNow);
        while (step > Totp.StepAt(DateTimeOffset.UtcNow) + 1)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        _usedSteps[signInName] = step;
        return step;
    }

    private async Task<string> SnapshotAsync(CancellationToken cancellationToken)
    {
        var audits = await fixture.QueryAsync(
            "SELECT (SELECT COUNT(*) FROM [AuditEvents] WHERE [Actor] = @actor) + (SELECT COUNT(*) FROM [PlatformAuditEvents] WHERE [Actor] = @actor);",
            cancellationToken,
            new Microsoft.Data.SqlClient.SqlParameter("@actor", Actor));
        var stamps = await fixture.QueryAsync(
            "SELECT [UserName], [SecurityStamp] FROM [AspNetUsers] WHERE [UserName] IN (N'demo@platform', N'admin@demo', N'manager@demo', N'employee@demo') ORDER BY [UserName];",
            cancellationToken);
        return $"{audits[0][0]}|{string.Join(";", stamps.Select(row => $"{row[0]}={row[1]}"))}";
    }

    private ServiceProvider DemoServices()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddInfrastructure(fixture.AdminConnectionString);
        services.AddDemoAccounts();
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static async Task TheDocsListEveryValueAsync(CancellationToken cancellationToken)
    {
        var readme = await File.ReadAllTextAsync(RepositoryFiles.PathOf("README.md"), cancellationToken);
        var allowlist = await File.ReadAllTextAsync(RepositoryFiles.PathOf(".gitleaks.toml"), cancellationToken);
        foreach (var person in DemoCredentials.All)
        {
            readme.ShouldContain(person.SignInName);
            readme.ShouldContain(person.Password);
            allowlist.ShouldContain(person.Password);
            if (person.AuthenticatorKey is { } key)
            {
                readme.ShouldContain(Totp.AuthenticatorUri(AuthenticatorEnrollment.Issuer, person.SignInName, key));
                allowlist.ShouldContain(key);
            }
        }
    }

    private static async Task ShouldAnswerAsync(BrowserClient browser, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        using var response = await browser.GetAsync(Employees.Path, cancellationToken);
        response.StatusCode.ShouldBe(expected);
    }

    private static async Task<JsonElement> AnsweredAsync(Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> sending, HttpStatusCode expected)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await BrowserClient.ProblemCodeAsync(response, TestContext.Current.CancellationToken);
    }
}
