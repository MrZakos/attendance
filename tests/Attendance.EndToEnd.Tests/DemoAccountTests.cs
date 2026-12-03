using System.Net;
using System.Text.Json;
using Attendance.Domain.Employees;
using Attendance.Domain.Tenants;
using Attendance.Infrastructure;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class DemoAccountTests(AppHostFixture fixture)
{
    private const string Actor = "system:demo-accounts";
    private const string DemoNames = "(N'demo@platform', N'admin@demo', N'manager@demo', N'employee@demo')";

    [Fact]
    public async Task TheReadmeAccountsWorkAndComeBackAfterVisitorsBreakThem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await TheDocsListEveryValueAsync(cancellationToken);
        (await CountAsync(
            $"SELECT (SELECT COUNT(*) FROM [AuditEvents] WHERE [Actor] = N'{Actor}' AND [Action] = N'demo.account-restored') + (SELECT COUNT(*) FROM [PlatformAuditEvents] WHERE [Actor] = N'{Actor}' AND [Action] = N'demo.account-restored');",
            cancellationToken)).ShouldBe(DemoCredentials.All.Count);
        await using var services = DemoServices();
        var demo = services.GetRequiredService<DemoAccounts>();

        var (resetCode, passkey, visitorCompany) = await BreakAsVisitorsWouldAsync(cancellationToken);
        using (passkey)
        {
            await demo.EnsureAsync(cancellationToken);

            var signedIn = await SignInAllAsync(cancellationToken);
            await TheDemoIsBackAsync(resetCode, passkey, cancellationToken);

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

            (await CountAsync($"SELECT COUNT(*) FROM [AuthSessions] s JOIN [AspNetUsers] u ON u.[Id] = s.[UserId] WHERE u.[UserName] IN {DemoNames};", cancellationToken)).ShouldBe(0);
            (await StatusOfAsync(visitorCompany, cancellationToken)).ShouldBe(TenantStatus.Suspended);
            await ShouldAnswerAsync(signedIn[1], HttpStatusCode.Unauthorized, cancellationToken);
            await demo.EnsureAsync(cancellationToken);
            (await StatusOfAsync(visitorCompany, cancellationToken)).ShouldBe(TenantStatus.Suspended);
            foreach (var browser in signedIn.Concat(await SignInAllAsync(cancellationToken)))
            {
                browser.Dispose();
            }
        }
    }

    private async Task<(string ResetCode, SoftwarePasskey Passkey, Guid VisitorCompany)> BreakAsVisitorsWouldAsync(CancellationToken cancellationToken)
    {
        var signedIn = await SignInAllAsync(cancellationToken);
        var (platform, admin, manager, employee) = (signedIn[0], signedIn[1], signedIn[2], signedIn[3]);
        var company = new People.Company(DemoCredentials.CompanyId, DemoCredentials.CompanyCode, DemoCredentials.Admin.SignInName, admin);
        var managerId = await fixture.EmployeeIdAsync(DemoCredentials.Manager.SignInName, cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(DemoCredentials.Employee.SignInName, cancellationToken);

        await manager.EnrolAuthenticatorAsync(cancellationToken);

        var resetCode = (await AnsweredAsync(admin.PostAsync($"{Employees.Path}/{managerId}/activation-code", null, cancellationToken)))
            .GetProperty("activationCode").GetString()!;
        await employee.EnrolAuthenticatorAsync(cancellationToken);
        await AnsweredAsync(admin.PostAsync($"{Employees.Path}/{employeeId}/deactivate", null, cancellationToken));
        await ReplaceTheManagerWithAVisitorAsync(company, cancellationToken);
        using (var settings = await admin.GetAsync("/api/v1/company/settings", cancellationToken))
        {
            await AnsweredAsync(admin.SendAsync(
                HttpMethod.Patch,
                "/api/v1/company/settings",
                new { requireEmployeeMfa = true },
                cancellationToken,
                ifMatch: settings.Headers.ETag!.Tag));
        }

        await admin.EnrolAuthenticatorAsync(cancellationToken);
        var (passkey, visitorCompany) = await BreakTheOperatorAsync(platform, cancellationToken);

        using var stranger = fixture.NewBrowser();
        for (var attempt = 0; attempt < AccountsRegistration.MaxFailedAccessAttempts; attempt++)
        {
            using var wrong = await stranger.PostAsync(
                "/auth/sign-in",
                new { signInName = DemoCredentials.Admin.SignInName, password = DemoCredentials.Admin.Password + attempt },
                cancellationToken);
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await CodeAsync(
            stranger.PostAsync("/auth/sign-in", new { signInName = DemoCredentials.Admin.SignInName, password = DemoCredentials.Admin.Password }, cancellationToken),
            HttpStatusCode.Unauthorized)).ShouldBe("invalid-credentials");
        foreach (var browser in signedIn)
        {
            browser.Dispose();
        }

        return (resetCode, passkey, visitorCompany);
    }

    private async Task<(SoftwarePasskey Passkey, Guid VisitorCompany)> BreakTheOperatorAsync(BrowserClient platform, CancellationToken cancellationToken)
    {
        var (visitorCompany, _) = await People.NewCompanyAsync(platform, cancellationToken);
        var passkey = new SoftwarePasskey();
        await platform.AddPasskeyAsync(passkey, cancellationToken);
        using (var passwordOnly = await SignInAsync(DemoCredentials.Operator, cancellationToken))
        {
            (await CodeAsync(passwordOnly.PostAsync("/auth/mfa/recovery-codes", null, cancellationToken), HttpStatusCode.Forbidden))
                .ShouldBe("reauthentication-required");
        }

        await platform.EnrolAuthenticatorAsync(cancellationToken);
        using (var withAuthenticator = fixture.NewBrowser())
        {
            (await withAuthenticator.SignInAsync(DemoCredentials.Operator.SignInName, DemoCredentials.Operator.Password, cancellationToken))
                .ShouldBe(BrowserClient.Authenticator);
        }

        await AnsweredAsync(platform.PostAsync("/auth/mfa/recovery-codes", null, cancellationToken));
        using (var suspended = await platform.PostAsync($"/api/v1/platform/tenants/{DemoCredentials.CompanyId.Value}/suspend", null, cancellationToken))
        {
            suspended.StatusCode.ShouldBe(HttpStatusCode.NoContent, await suspended.Content.ReadAsStringAsync(cancellationToken));
        }

        return (passkey, visitorCompany);
    }

    private async Task ReplaceTheManagerWithAVisitorAsync(People.Company company, CancellationToken cancellationToken)
    {
        var visitor = await People.HiredEmployeeAsync(company, "visitor", "Visitor", cancellationToken);
        var team = DemoCredentials.TeamId.Value;
        await AnsweredAsync(Teams.SetManagersAsync(
            company,
            team,
            await Teams.VersionAsync(company, team, cancellationToken),
            [await fixture.EmployeeIdAsync(visitor.SignInName, cancellationToken)],
            cancellationToken));
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(visitor.SignInName, visitor.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(visitor.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
    }

    private async Task<TenantStatus> StatusOfAsync(Guid company, CancellationToken cancellationToken) =>
        (TenantStatus)(byte)(await fixture.QueryAsync(
            "SELECT [Status] FROM [Tenants] WHERE [Id] = @company;",
            cancellationToken,
            new SqlParameter("@company", company))).ShouldHaveSingleItem()[0];

    private async Task TheDemoIsBackAsync(string resetCode, SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        using (var attempt = fixture.NewBrowser())
        {
            (await CodeAsync(
                attempt.PostAsync("/auth/activate", new { signInName = DemoCredentials.Manager.SignInName, code = resetCode, password = DemoCredentials.Manager.Password }, cancellationToken),
                HttpStatusCode.BadRequest)).ShouldBe("activation-code-invalid");
        }

        using (var visitor = fixture.NewBrowser())
        {
            (await CodeAsync(visitor.PasskeySignInResponseAsync(passkey, cancellationToken), HttpStatusCode.Unauthorized)).ShouldBe("invalid-credentials");
        }

        (await CountAsync(
            $"""
            SELECT (SELECT COUNT(*) FROM [AspNetUsers] WHERE [UserName] IN {DemoNames} AND [TwoFactorEnabled] = 1)
                 + (SELECT COUNT(*) FROM [AspNetUserPasskeys] p JOIN [AspNetUsers] u ON u.[Id] = p.[UserId] WHERE u.[UserName] IN {DemoNames})
                 + (SELECT COUNT(*) FROM [AspNetUserTokens] t JOIN [AspNetUsers] u ON u.[Id] = t.[UserId]
                    WHERE u.[UserName] IN {DemoNames} AND t.[Name] IN (N'AuthenticatorKey', N'RecoveryCodes', N'PendingAuthenticatorKey'));
            """,
            cancellationToken)).ShouldBe(0);
        foreach (var person in new[] { DemoCredentials.Manager, DemoCredentials.Employee })
        {
            (await fixture.TeamOfAsync(person.SignInName, cancellationToken)).ShouldBe(DemoCredentials.TeamId.Value, person.SignInName);
            var status = await fixture.QueryAsync(
                "SELECT e.[Status] FROM [Employees] e JOIN [AspNetUsers] u ON u.[Id] = e.[UserId] WHERE u.[UserName] = @name;",
                cancellationToken,
                new SqlParameter("@name", person.SignInName));
            ((byte)status.ShouldHaveSingleItem()[0]).ShouldBe((byte)EmployeeStatus.Active, person.SignInName);
        }

        (await fixture.IsManagerAsync(DemoCredentials.Manager.SignInName, cancellationToken)).ShouldBeTrue();
        (await fixture.IsManagerAsync(DemoCredentials.Employee.SignInName, cancellationToken)).ShouldBeFalse();
        (await CountAsync(
            $"""
            SELECT COUNT(*) FROM [TeamManagers] m JOIN [Employees] e ON e.[Id] = m.[EmployeeId] JOIN [AspNetUsers] u ON u.[Id] = e.[UserId]
            WHERE m.[TeamId] = '{DemoCredentials.TeamId.Value}' AND u.[UserName] = N'manager@demo';
            """,
            cancellationToken)).ShouldBe(1);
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
        (await browser.SignInAsync(person.SignInName, person.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn, person.SignInName);
        var session = await browser.SessionAsync(cancellationToken);
        session.GetProperty("mfaRequired").GetBoolean().ShouldBeFalse(person.SignInName);
        session.GetProperty("mfaSatisfied").GetBoolean().ShouldBeTrue(person.SignInName);
        return browser;
    }

    private async Task<string> SnapshotAsync(CancellationToken cancellationToken)
    {
        var audits = await CountAsync(
            $"SELECT (SELECT COUNT(*) FROM [AuditEvents] WHERE [Actor] = N'{Actor}') + (SELECT COUNT(*) FROM [PlatformAuditEvents] WHERE [Actor] = N'{Actor}');",
            cancellationToken);
        var accounts = await fixture.QueryAsync(
            $"SELECT [UserName], [SecurityStamp], [ConcurrencyStamp] FROM [AspNetUsers] WHERE [UserName] IN {DemoNames} ORDER BY [UserName];",
            cancellationToken);
        var roles = await fixture.QueryAsync(
            $"""
            SELECT u.[UserName], r.[Name] FROM [AspNetUserRoles] m JOIN [AspNetUsers] u ON u.[Id] = m.[UserId] JOIN [AspNetRoles] r ON r.[Id] = m.[RoleId]
            WHERE u.[UserName] IN {DemoNames} ORDER BY u.[UserName], r.[Name];
            """,
            cancellationToken);
        var versions = await fixture.QueryAsync(
            $"""
            SELECT [RowVersion] FROM [Tenants] WHERE [Id] = '{DemoCredentials.CompanyId.Value}'
            UNION ALL SELECT [RowVersion] FROM [Teams] WHERE [Id] = '{DemoCredentials.TeamId.Value}';
            """,
            cancellationToken);
        return string.Join(
            "|",
            audits,
            string.Join(";", accounts.Select(row => string.Join(",", row))),
            string.Join(";", roles.Select(row => string.Join(",", row))),
            string.Join(";", versions.Select(row => Convert.ToHexString((byte[])row[0]))));
    }

    private async Task<int> CountAsync(string sql, CancellationToken cancellationToken) =>
        (int)(await fixture.QueryAsync(sql, cancellationToken)).ShouldHaveSingleItem()[0];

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
        }

        readme.ShouldNotContain("otpauth://");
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
