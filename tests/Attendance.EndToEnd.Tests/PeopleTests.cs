using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class PeopleTests(AppHostFixture fixture)
{
    private const string PeopleList = "/api/v1/attendance/people";

    [Fact]
    public async Task AManagerReachesTheirTeamsTheirMembersAndThemselvesWhileAnAdminReachesTheCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (bar, _) = await Teams.CreateAsync(company, "Bar", cancellationToken);
        var cook = await Crew.HireAsync(company, "cook", kitchen, "Cook", "P-1003", cancellationToken);
        var barista = await Crew.HireAsync(company, "barista", bar, "Barista", "P-1001", cancellationToken);
        var floater = await Crew.HireAsync(company, "floater", null, "Floater", "P-1002", cancellationToken);
        var (manager, managerEmployee) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        using (var deactivated = await company.Admin.PostAsync($"{Employees.Path}/{floater.EmployeeId}/deactivate", null, cancellationToken))
        {
            deactivated.StatusCode.ShouldBe(HttpStatusCode.OK, await deactivated.Content.ReadAsStringAsync(cancellationToken));
        }

        var managerView = await ReadAsync(manager, cancellationToken);
        var adminView = await ReadAsync(company.Admin, cancellationToken);

        managerView.Teams.ShouldBe([kitchen]);
        managerView.People.ShouldBe([(managerEmployee, true), (cook.EmployeeId, true)]);
        adminView.Teams.ShouldBe([bar, kitchen]);
        adminView.People.ShouldBe([(managerEmployee, true), (barista.EmployeeId, true), (floater.EmployeeId, false), (cook.EmployeeId, true)]);
    }

    [Fact]
    public async Task AnEmployeeWhoManagesNoTeamIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await Crew.HireAsync(company, "plain", null, cancellationToken);
        var employee = await Crew.SignedInAsync(fixture, hired, cancellationToken);

        using var response = await employee.GetAsync(PeopleList, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<(List<Guid> Teams, List<(Guid Employee, bool Active)> People)> ReadAsync(BrowserClient client, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(PeopleList, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return (
            [.. body.GetProperty("teams").EnumerateArray().Select(team => team.GetProperty("id").GetGuid())],
            [.. body.GetProperty("people").EnumerateArray().Select(person => (person.GetProperty("employeeId").GetGuid(), person.GetProperty("active").GetBoolean()))]);
    }
}
