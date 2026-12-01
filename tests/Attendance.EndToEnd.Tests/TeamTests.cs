using System.Net;
using System.Text.Json;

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
        var (floor, _) = await Teams.CreateAsync(company, "Floor", cancellationToken);

        using (var promoted = await SetManagers(company, floor, employeeId))
        {
            promoted.StatusCode.ShouldBe(HttpStatusCode.OK, await promoted.Content.ReadAsStringAsync(cancellationToken));
            (await promoted.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("managers")[0].GetGuid().ShouldBe(employeeId);
        }

        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeTrue();
        (await StatusOnceRefreshedAsync(employee.Browser, HttpStatusCode.Forbidden, cancellationToken)).ShouldBe("mfa-required");

        using (var demoted = await SetManagers(company, floor))
        {
            demoted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeFalse();
        await StatusOnceRefreshedAsync(employee.Browser, HttpStatusCode.OK, cancellationToken);
    }

    [Fact]
    public async Task UnknownOrDeactivatedEmployeesCannotManage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "otto", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        var (floor, _) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        await fixture.ExecuteAsync(
            "UPDATE [Employees] SET [Status] = 1 WHERE [Id] = @id;",
            cancellationToken,
            new Microsoft.Data.SqlClient.SqlParameter("@id", employeeId));

        (await CodeAsync(SetManagers(company, floor, Guid.NewGuid()), HttpStatusCode.NotFound)).ShouldBe("not-found");
        (await CodeAsync(SetManagers(company, floor, employeeId), HttpStatusCode.Conflict)).ShouldBe("employee-inactive");
        (await CodeAsync(company.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{floor}/managers", new { }, cancellationToken), HttpStatusCode.BadRequest)).ShouldBe("invalid-request");
    }

    [Fact]
    public async Task AnEmployeeCanBeAddedIntoATeam()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);

        using (var added = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber = "P-7001", displayName = "Kai", localName = "kai", teamId = kitchen },
            cancellationToken))
        {
            added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync(cancellationToken));
        }

        (await CodeAsync(
            company.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-7002", displayName = "Lea", localName = "lea", teamId = Guid.NewGuid() }, cancellationToken),
            HttpStatusCode.NotFound)).ShouldBe("not-found");
        using var list = await company.Admin.GetAsync(Teams.Path, cancellationToken);
        (await list.Content.ReadFromJsonAsync<JsonElement>(cancellationToken))[0].GetProperty("activeMembers").GetInt32().ShouldBe(1);
    }

    private static Task<HttpResponseMessage> Rename(People.Company company, Guid team, string name, string? ifMatch) =>
        company.Admin.SendAsync(HttpMethod.Patch, $"{Teams.Path}/{team}", new { name }, TestContext.Current.CancellationToken, ifMatch: ifMatch);

    private static Task<HttpResponseMessage> SetManagers(People.Company company, Guid team, params Guid[] employeeIds) =>
        company.Admin.SendAsync(HttpMethod.Put, $"{Teams.Path}/{team}/managers", new { employeeIds }, TestContext.Current.CancellationToken);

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
