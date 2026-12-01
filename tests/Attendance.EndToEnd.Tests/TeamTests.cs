using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

public sealed class TeamTests(AppHostFixture fixture)
{
    private static readonly TimeSpan SessionRefresh = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task AdminCreatesListsAndRenamesTeams()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, " Kitchen ", cancellationToken);

        (await CodeAsync(company.Admin.PostAsync(Teams.Path, new { name = "kitchen" }, cancellationToken), HttpStatusCode.Conflict)).ShouldBe("team-name-taken");
        (await CodeAsync(company.Admin.PostAsync(Teams.Path, new { name = "  " }, cancellationToken), HttpStatusCode.BadRequest)).ShouldBe("invalid-request");
        (await CodeAsync(Rename(company, kitchen, "Service", null), HttpStatusCode.PreconditionRequired)).ShouldBe("precondition-required");
        (await CodeAsync(Rename(company, kitchen, "Service", "*"), HttpStatusCode.PreconditionRequired)).ShouldBe("precondition-required");
        (await CodeAsync(Rename(company, kitchen, "Service", "\"AAAAAAAAAAA=\""), HttpStatusCode.PreconditionFailed)).ShouldBe("stale-version");

        using var renamed = await Rename(company, kitchen, "Service", $"\"{version}\"");
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(cancellationToken));
        var newVersion = renamed.Headers.ETag!.Tag;
        string.Equals(newVersion, $"\"{version}\"", StringComparison.Ordinal).ShouldBeFalse();
        (await CodeAsync(Rename(company, kitchen, "Bar", $"\"{version}\""), HttpStatusCode.PreconditionFailed)).ShouldBe("stale-version");
        using (var unchanged = await Rename(company, kitchen, "Service", newVersion))
        {
            unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var list = await company.Admin.GetAsync(Teams.Path, cancellationToken);
        var teams = await list.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        teams.EnumerateArray().Select(team => team.GetProperty("name").GetString()).ShouldBe(["Service"]);
    }

    [Fact]
    public async Task AManagerMustUseASecondFactorOnceAssigned()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "ella", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(employee.SignInName, cancellationToken);
        var (floor, version) = await Teams.CreateAsync(company, "Floor", cancellationToken);

        version = await ManagersAsync(company, floor, version, employeeId);

        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeTrue();
        (await StatusOnceRefreshedAsync(employee.Browser, HttpStatusCode.Forbidden, cancellationToken)).ShouldBe("mfa-required");

        await ManagersAsync(company, floor, version);

        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeFalse();
        await StatusOnceRefreshedAsync(employee.Browser, HttpStatusCode.OK, cancellationToken);
    }

    [Fact]
    public async Task ManagersNeedTheTeamsCurrentVersion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "olga", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        var (floor, version) = await Teams.CreateAsync(company, "Floor", cancellationToken);

        (await CodeAsync(
            company.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{floor}/managers", new { employeeIds = new[] { employeeId } }, cancellationToken),
            HttpStatusCode.PreconditionRequired)).ShouldBe("precondition-required");
        var changed = await ManagersAsync(company, floor, version, employeeId);

        string.Equals(changed, version, StringComparison.Ordinal).ShouldBeFalse();
        (await ManagersAsync(company, floor, version, employeeId)).ShouldBe(changed);
        (await CodeAsync(Teams.SetManagersAsync(company, floor, version, [], cancellationToken), HttpStatusCode.PreconditionFailed)).ShouldBe("stale-version");
        (await fixture.IsManagerAsync(hired.SignInName, cancellationToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task AManagerOfTwoTeamsKeepsTheRoleUntilRemovedFromBoth()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "max", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        var (floor, floorVersion) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        var (bar, barVersion) = await Teams.CreateAsync(company, "Bar", cancellationToken);
        floorVersion = await ManagersAsync(company, floor, floorVersion, employeeId);
        barVersion = await ManagersAsync(company, bar, barVersion, employeeId);

        await ManagersAsync(company, floor, floorVersion);
        (await fixture.IsManagerAsync(hired.SignInName, cancellationToken)).ShouldBeTrue();

        await ManagersAsync(company, bar, barVersion);
        (await fixture.IsManagerAsync(hired.SignInName, cancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task AnyManagersChangeRemovesAStrayManagerRole()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var stray = await People.HiredEmployeeAsync(company, "rita", cancellationToken);
        var (floor, version) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        await fixture.GrantManagerRoleAsync(stray.SignInName, cancellationToken);
        (await fixture.IsManagerAsync(stray.SignInName, cancellationToken)).ShouldBeTrue();

        await ManagersAsync(company, floor, version);

        (await fixture.IsManagerAsync(stray.SignInName, cancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task UnknownOrDeactivatedEmployeesCannotManage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "otto", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        var (floor, version) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        await fixture.ExecuteAsync("UPDATE [Employees] SET [Status] = 1 WHERE [Id] = @id;", cancellationToken, new SqlParameter("@id", employeeId));

        (await CodeAsync(Teams.SetManagersAsync(company, floor, version, [Guid.NewGuid()], cancellationToken), HttpStatusCode.NotFound)).ShouldBe("not-found");
        (await CodeAsync(Teams.SetManagersAsync(company, floor, version, [employeeId], cancellationToken), HttpStatusCode.Conflict)).ShouldBe("employee-inactive");
        (await CodeAsync(
            company.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{floor}/managers", new { }, cancellationToken, ifMatch: $"\"{version}\""),
            HttpStatusCode.BadRequest)).ShouldBe("invalid-request");
    }

    [Fact]
    public async Task AnEmployeeJoinsATeamWhenAddedOrAddedAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (bar, _) = await Teams.CreateAsync(company, "Bar", cancellationToken);

        var kai = await AddKaiAsync(company, kitchen);
        (await fixture.TeamOfAsync(kai, cancellationToken)).ShouldBe(kitchen);

        await AddKaiAsync(company, bar);
        (await fixture.TeamOfAsync(kai, cancellationToken)).ShouldBe(bar);

        (await CodeAsync(
            company.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-7002", displayName = "Lea", localName = "lea", teamId = Guid.NewGuid() }, cancellationToken),
            HttpStatusCode.NotFound)).ShouldBe("not-found");
    }

    private static async Task<string> AddKaiAsync(People.Company company, Guid team)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var added = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber = "P-7001", displayName = "Kai", localName = "kai", teamId = team },
            cancellationToken);
        var body = await added.Content.ReadAsStringAsync(cancellationToken);
        added.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        return JsonSerializer.Deserialize<JsonElement>(body).GetProperty("signInName").GetString()!;
    }

    private static async Task<string> ManagersAsync(People.Company company, Guid team, string version, params Guid[] employeeIds)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var response = await Teams.SetManagersAsync(company, team, version, employeeIds, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var answer = JsonSerializer.Deserialize<JsonElement>(body);
        answer.GetProperty("managers").EnumerateArray().Select(manager => manager.GetGuid()).ShouldBe(employeeIds, ignoreOrder: true);
        return answer.GetProperty("version").GetString()!;
    }

    private static Task<HttpResponseMessage> Rename(People.Company company, Guid team, string name, string? ifMatch) =>
        company.Admin.SendAsync(HttpMethod.Patch, $"{Teams.Path}/{team}", new { name }, TestContext.Current.CancellationToken, ifMatch: ifMatch);

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> sending, HttpStatusCode expected)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await BrowserClient.ProblemCodeAsync(response, TestContext.Current.CancellationToken);
    }

    private static async Task<string?> StatusOnceRefreshedAsync(BrowserClient browser, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + SessionRefresh;
        while (true)
        {
            using var status = await browser.GetAsync("/api/v1/me/status", cancellationToken);
            if (status.StatusCode == expected || DateTimeOffset.UtcNow > deadline)
            {
                status.StatusCode.ShouldBe(expected);
                return await BrowserClient.ProblemCodeAsync(status, cancellationToken);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }
}
