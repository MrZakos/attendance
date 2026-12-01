using System.Net;
using System.Text.Json;
using Attendance.Domain.Shifts;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class EmployeeManagementTests(AppHostFixture fixture)
{
    [Fact]
    public async Task AdminListsEmployeesPageByPageAndByTeam()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        await Employees.AddAsync(company, "P-3", "cara", null, cancellationToken);
        await Employees.AddAsync(company, "P-1", "anna", kitchen, cancellationToken);
        await Employees.AddAsync(company, "P-2", "ben", kitchen, cancellationToken);

        var first = await Employees.ReadAsync(company, $"{Employees.Path}?limit=2", cancellationToken);
        var next = first.GetProperty("next").GetString();
        var second = await Employees.ReadAsync(company, $"{Employees.Path}?limit=2&after={Uri.EscapeDataString(next!)}", cancellationToken);
        var inKitchen = await Employees.ReadAsync(company, $"{Employees.Path}?teamId={kitchen}", cancellationToken);
        var inactive = await Employees.ReadAsync(company, $"{Employees.Path}?status=Inactive", cancellationToken);

        Numbers(first).ShouldBe(["P-1", "P-2"]);
        Numbers(second).ShouldBe(["P-3"]);
        second.GetProperty("next").ValueKind.ShouldBe(JsonValueKind.Null);
        Numbers(inKitchen).ShouldBe(["P-1", "P-2"]);
        Numbers(inactive).ShouldBeEmpty();
        first.GetProperty("items")[0].GetProperty("activated").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task AnEditNeedsTheCurrentVersion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (anna, _) = await Employees.AddAsync(company, "P-1", "anna", null, cancellationToken);
        var version = await Employees.VersionAsync(company, anna, cancellationToken);

        (await CodeAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, null, cancellationToken), HttpStatusCode.PreconditionRequired))
            .ShouldBe("precondition-required");
        (await CodeAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, "stale", cancellationToken), HttpStatusCode.PreconditionFailed))
            .ShouldBe("stale-version");
        var edited = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, version, cancellationToken));
        var repeated = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, version, cancellationToken));
        var cleared = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", null, edited.GetProperty("version").GetString(), cancellationToken));

        edited.GetProperty("displayName").GetString().ShouldBe("Anna Meier");
        edited.GetProperty("teamId").GetGuid().ShouldBe(kitchen);
        repeated.GetProperty("version").GetString().ShouldBe(edited.GetProperty("version").GetString());
        cleared.GetProperty("teamId").ValueKind.ShouldBe(JsonValueKind.Null);
        (await CodeAsync(
            company.Admin.SendAsync(HttpMethod.Put, $"{Employees.Path}/{anna}", new { displayName = "Anna" }, cancellationToken, ifMatch: $"\"{cleared.GetProperty("version").GetString()}\""),
            HttpStatusCode.BadRequest)).ShouldBe("invalid-request");
    }

    [Fact]
    public async Task DeactivationEndsAccessFlagsTheOpenShiftAndRemovesManagement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "dora", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(employee.SignInName, cancellationToken);
        var (floor, floorVersion) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);
        using (var promoted = await Teams.SetManagersAsync(company, floor, floorVersion, [employeeId], cancellationToken))
        {
            promoted.StatusCode.ShouldBe(HttpStatusCode.OK, await promoted.Content.ReadAsStringAsync(cancellationToken));
        }

        var managedVersion = await Teams.VersionAsync(company, floor, cancellationToken);

        var deactivated = await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/deactivate", null, cancellationToken));

        deactivated.GetProperty("status").GetString().ShouldBe("Inactive");
        deactivated.GetProperty("accountActive").GetBoolean().ShouldBeFalse();
        string.Equals(await Teams.VersionAsync(company, floor, cancellationToken), managedVersion, StringComparison.Ordinal).ShouldBeFalse();
        (await fixture.AuditAsync(company.Id, "employee.deactivated", cancellationToken)).ShouldHaveSingleItem();
        ((string)(await fixture.AuditAsync(company.Id, "shift.flagged", cancellationToken)).ShouldHaveSingleItem()[0]).ShouldContain("employee-deactivated");
        using (var status = await employee.Browser.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[0].ShouldBe((byte)ShiftStatus.MissingClockOut);
        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeFalse();
        (await Employees.ReadAsync(company, Teams.Path, cancellationToken))[0].GetProperty("managers").GetArrayLength().ShouldBe(0);
        using var browser = fixture.NewBrowser();
        (await CodeAsync(browser.PostAsync("/auth/sign-in", new { signInName = employee.SignInName, password = People.Password }, cancellationToken), HttpStatusCode.Forbidden))
            .ShouldBe("account-inactive");

        var reactivated = await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/reactivate", null, cancellationToken));

        reactivated.GetProperty("status").GetString().ShouldBe("Active");
        reactivated.GetProperty("accountActive").GetBoolean().ShouldBeTrue();
        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
    }

    private static string?[] Numbers(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("personnelNumber").GetString())];

    private static async Task<JsonElement> AnsweredAsync(Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Headers.ETag.ShouldNotBeNull();
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> sending, HttpStatusCode expected)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await BrowserClient.ProblemCodeAsync(response, TestContext.Current.CancellationToken);
    }
}
