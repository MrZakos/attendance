using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class PresenceTests
{
    private readonly AppHostFixture _fixture;

    public PresenceTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task AManagerSeesWhoOfTheirTeamsIsClockedInNow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var cook = await Crew.HireAsync(company, "cook", kitchen, cancellationToken);
        var waiter = await Crew.HireAsync(company, "waiter", null, cancellationToken);
        var (manager, _) = await Crew.ManagerAsync(_fixture, company, kitchen, version, cancellationToken);

        foreach (var person in new[] { cook, waiter })
        {
            var browser = await Crew.SignedInAsync(_fixture, person, cancellationToken);
            (await ManualShifts.StatusOf(browser.ClockAsync("clock-in", Guid.NewGuid(), cancellationToken))).ShouldBe(HttpStatusCode.Created);
        }

        (await PresentAsync(manager, "/api/v1/attendance/presence", cancellationToken)).ShouldBe([cook.EmployeeId]);
        (await PresentAsync(company.Admin, "/api/v1/attendance/presence", cancellationToken)).Order().ShouldBe(new[] { cook.EmployeeId, waiter.EmployeeId }.Order());
        (await PresentAsync(company.Admin, $"/api/v1/attendance/presence?teamId={kitchen}", cancellationToken)).ShouldBe([cook.EmployeeId]);
    }

    private static async Task<List<Guid>> PresentAsync(BrowserClient client, string path, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(path, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return [.. body.GetProperty("people").EnumerateArray().Select(person => person.GetProperty("employeeId").GetGuid())];
    }
}
