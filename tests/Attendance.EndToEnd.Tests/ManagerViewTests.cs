using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class ManagerViewTests(AppHostFixture fixture)
{
    private const string November = "from=2026-11-01&to=2026-11-30";

    [Fact]
    public async Task AManagerPagesThroughTheirTeamsShiftsSharingAStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var anna = (await Crew.HireAsync(company, "anna", kitchen, cancellationToken)).EmployeeId;
        var ben = (await Crew.HireAsync(company, "ben", kitchen, cancellationToken)).EmployeeId;
        var (manager, _) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        await AddedIdAsync(company, anna, "2026-11-02", cancellationToken);
        await AddedIdAsync(company, ben, "2026-11-02", cancellationToken);
        var later = await AddedIdAsync(company, anna, "2026-11-03", cancellationToken);

        var everyPage = await PagesAsync(manager, $"{ManualShifts.Path}?{November}&limit=1", cancellationToken);

        everyPage.Select(ShiftIdOf).Distinct().Count().ShouldBe(3);
        everyPage.Take(2).Select(EmployeeIdOf).Order().ShouldBe(new[] { anna, ben }.Order());
        ShiftIdOf(everyPage[2]).ShouldBe(later);
        everyPage.Single(item => EmployeeIdOf(item) == ben).GetProperty("displayName").GetString().ShouldBe("Person ben");
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&flag=late", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-12-31", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task MarksAndFiltersPickTheRightShifts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (bar, _) = await Teams.CreateAsync(company, "Bar", cancellationToken);
        var anna = (await Crew.HireAsync(company, "anna", kitchen, cancellationToken)).EmployeeId;
        var ben = (await Crew.HireAsync(company, "ben", kitchen, cancellationToken)).EmployeeId;
        var outsider = (await Crew.HireAsync(company, "otto", bar, cancellationToken)).EmployeeId;
        var (manager, mona) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        var voided = await AddedIdAsync(company, anna, "2026-11-03", cancellationToken);
        var annas = await AddedIdAsync(company, anna, "2026-11-02", cancellationToken);
        var corrected = await AddedIdAsync(company, ben, "2026-11-02", cancellationToken);
        var monas = await AddedIdAsync(company, mona, "2026-11-02", cancellationToken);
        await AddedIdAsync(company, outsider, "2026-11-02", cancellationToken);
        var flagged = Crew.Flagged(company, ben, "2026-11-05T08:00:00+01:00");
        await Crew.InsertAsync(fixture, company, [flagged], cancellationToken);
        (await ManualShifts.StatusOf(ManualShifts.VoidAsync(company.Admin, voided, "0", "Entered twice", cancellationToken))).ShouldBe(HttpStatusCode.OK);
        var later = new { end = "2026-11-02T14:00", reason = "Stayed for stock" };
        (await ManualShifts.StatusOf(ManualShifts.CorrectAsync(company.Admin, corrected, "0", later, cancellationToken))).ShouldBe(HttpStatusCode.OK);

        (await IdsAsync(manager, "flag=missing-clock-out", cancellationToken)).ShouldBe([flagged.Id.Value]);
        (await IdsAsync(manager, "flag=manual", cancellationToken)).Order().ShouldBe(new[] { annas, voided, corrected, monas }.Order());
        (await IdsAsync(manager, "flag=voided", cancellationToken)).ShouldBe([voided]);
        (await IdsAsync(manager, "flag=corrected", cancellationToken)).ShouldBe([corrected]);
        (await IdsAsync(manager, $"employeeId={mona}", cancellationToken)).ShouldBe([monas]);
        (await IdsAsync(manager, $"employeeId={anna}", cancellationToken)).ShouldBe([annas, voided]);
        (await IdsAsync(company.Admin, $"teamId={bar}", cancellationToken)).Count.ShouldBe(1);
        (await IdsAsync(company.Admin, "limit=100", cancellationToken)).Count.ShouldBe(6);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&employeeId={outsider}", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&teamId={bar}", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PresenceShowsOpenShiftsOnlyOldestFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var anna = (await Crew.HireAsync(company, "anna", kitchen, cancellationToken)).EmployeeId;
        var ben = (await Crew.HireAsync(company, "ben", kitchen, cancellationToken)).EmployeeId;
        var (manager, mona) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        await Crew.InsertAsync(
            fixture,
            company,
            [
                Crew.Open(company, anna, Iso(now.AddHours(-2)), Guid.Parse("00000000-0000-0000-0000-000000000001")),
                Crew.Flagged(company, ben, Iso(now.AddHours(-30))),
                Crew.Open(company, mona, Iso(now.AddHours(-3)), Guid.Parse("00000000-0000-0000-0000-000000000002")),
            ],
            cancellationToken);

        using var response = await manager.GetAsync("/api/v1/attendance/presence", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        body.GetProperty("people").EnumerateArray().Select(EmployeeIdOf).ShouldBe([mona, anna]);
    }

    private static string Iso(DateTimeOffset moment) => moment.ToString("o", CultureInfo.InvariantCulture);

    private static Guid ShiftIdOf(JsonElement item) => item.GetProperty("shift").GetProperty("shiftId").GetGuid();

    private static Guid EmployeeIdOf(JsonElement item) => item.GetProperty("employeeId").GetGuid();

    private static async Task<Guid> AddedIdAsync(People.Company company, Guid employee, string day, CancellationToken cancellationToken) =>
        (await ManualShifts.AddedAsync(company.Admin, employee, $"{day}T08:00", $"{day}T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();

    private static async Task<List<JsonElement>> PagesAsync(BrowserClient client, string first, CancellationToken cancellationToken)
    {
        var items = new List<JsonElement>();
        string? next = first;
        while (next is not null)
        {
            using var response = await client.GetAsync(next, cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
            var page = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            items.AddRange(page.GetProperty("items").EnumerateArray());
            next = page.GetProperty("next").GetString() is { } cursor ? $"{first}&after={Uri.EscapeDataString(cursor)}" : null;
            items.Count.ShouldBeLessThan(10);
        }

        return items;
    }

    private static async Task<List<Guid>> IdsAsync(BrowserClient client, string filter, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"{ManualShifts.Path}?{November}&{filter}", cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return [.. page.GetProperty("items").EnumerateArray().Select(ShiftIdOf)];
    }
}
