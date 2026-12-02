using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

public sealed class ManagerViewTests(AppHostFixture fixture)
{
    private const string November = "from=2026-11-01&to=2026-11-30";

    [Fact]
    public async Task AManagerListsTheirTeamsShiftsWithMarksAndPages()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (bar, _) = await Teams.CreateAsync(company, "Bar", cancellationToken);
        var anna = (await Crew.HireAsync(company, "anna", kitchen, cancellationToken)).EmployeeId;
        var ben = (await Crew.HireAsync(company, "ben", kitchen, cancellationToken)).EmployeeId;
        var outsider = (await Crew.HireAsync(company, "otto", bar, cancellationToken)).EmployeeId;
        var (manager, _) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        await ManualShifts.AddedAsync(company.Admin, anna, "2026-11-02T08:00", "2026-11-02T12:00", cancellationToken);
        var voided = (await ManualShifts.AddedAsync(company.Admin, anna, "2026-11-03T08:00", "2026-11-03T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();
        var corrected = (await ManualShifts.AddedAsync(company.Admin, ben, "2026-11-02T08:00", "2026-11-02T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();
        await ManualShifts.AddedAsync(company.Admin, outsider, "2026-11-02T08:00", "2026-11-02T12:00", cancellationToken);
        (await ManualShifts.StatusOf(ManualShifts.VoidAsync(company.Admin, voided, "0", "Entered twice", cancellationToken))).ShouldBe(HttpStatusCode.OK);
        var later = new { end = "2026-11-02T14:00", reason = "Stayed for stock" };
        (await ManualShifts.StatusOf(ManualShifts.CorrectAsync(company.Admin, corrected, "0", later, cancellationToken))).ShouldBe(HttpStatusCode.OK);

        var everyPage = await PagesAsync(manager, $"{ManualShifts.Path}?{November}&limit=1", cancellationToken);

        everyPage.Select(ShiftIdOf).Distinct().Count().ShouldBe(3);
        everyPage.Take(2).Select(item => item.GetProperty("employeeId").GetGuid()).Order().ShouldBe(new[] { anna, ben }.Order());
        ShiftIdOf(everyPage[2]).ShouldBe(voided);
        everyPage.Select(item => item.GetProperty("shift").GetProperty("status").GetString()).ShouldBe(["Closed", "Closed", "Voided"]);
        everyPage.Single(item => item.GetProperty("employeeId").GetGuid() == ben).GetProperty("displayName").GetString().ShouldBe("Person ben");
        (await ShiftIdsAsync(manager, $"{ManualShifts.Path}?{November}&flag=voided", cancellationToken)).ShouldBe([voided]);
        (await ShiftIdsAsync(manager, $"{ManualShifts.Path}?{November}&flag=corrected", cancellationToken)).ShouldBe([corrected]);
        (await ShiftIdsAsync(company.Admin, $"{ManualShifts.Path}?{November}", cancellationToken)).Count.ShouldBe(4);
        (await ShiftIdsAsync(company.Admin, $"{ManualShifts.Path}?{November}&teamId={bar}", cancellationToken)).Count.ShouldBe(1);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&employeeId={outsider}", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&teamId={bar}", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?{November}&flag=late", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-12-31", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
    }

    private static Guid ShiftIdOf(JsonElement item) => item.GetProperty("shift").GetProperty("shiftId").GetGuid();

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

    private static async Task<List<Guid>> ShiftIdsAsync(BrowserClient client, string path, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(path, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("shift").GetProperty("shiftId").GetGuid())];
    }
}
