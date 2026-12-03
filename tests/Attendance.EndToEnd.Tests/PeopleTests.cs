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
        var cook = await Crew.HireAsync(company, "cook", kitchen, cancellationToken);
        var barista = await Crew.HireAsync(company, "barista", bar, cancellationToken);
        var floater = await Crew.HireAsync(company, "floater", null, cancellationToken);
        var (manager, managerEmployee) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);

        var managerView = await ReadAsync(manager, cancellationToken);
        var adminView = await ReadAsync(company.Admin, cancellationToken);

        managerView.Teams.ShouldBe([kitchen]);
        managerView.People.ShouldBe([cook.EmployeeId, managerEmployee], ignoreOrder: true);
        adminView.Teams.ShouldBe([bar, kitchen], ignoreOrder: true);
        adminView.People.ShouldBe([cook.EmployeeId, barista.EmployeeId, floater.EmployeeId, managerEmployee], ignoreOrder: true);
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

    private static async Task<(List<Guid> Teams, List<Guid> People)> ReadAsync(BrowserClient client, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(PeopleList, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return (
            [.. body.GetProperty("teams").EnumerateArray().Select(team => team.GetProperty("id").GetGuid())],
            [.. body.GetProperty("people").EnumerateArray().Select(person => person.GetProperty("employeeId").GetGuid())]);
    }
}
