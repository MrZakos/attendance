using System.Net;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class AuditFlowTests(AppHostFixture fixture, BrowserFixture browser) : IDisposable
{
    private const string ShiftsPath = "/api/v1/attendance/shifts";

    [Fact]
    public async Task TheAuditLogNamesWhoClockedInCorrectedExportedAndSignedInAndLeadsToTheShift()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await AnnaClocksInHerManagerCorrectsAndTheAdminExportsAsync(company, cancellationToken);

        await using var web = await AdminPages.SignInAsync(fixture, browser, company, WebPage.Desktop, cancellationToken);
        await AdminPages.OpenTabAsync(web, "Prüfprotokoll");
        await Expect(web.Heading("Prüfprotokoll")).ToBeVisibleAsync();
        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Woche", Exact = true }).ClickAsync();
        var log = web.Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Prüfprotokoll" });
        await Expect(Row(log, "Eingestempelt")).ToContainTextAsync("Anna Keller");
        await Expect(Row(log, "Schicht korrigiert")).ToContainTextAsync("Person mona");
        await Expect(Row(log, "Daten exportiert")).ToContainTextAsync("Company Admin");
        await Expect(log.GetByText("Plattformbetrieb").First).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("admin-audit");

        await FiltersByActionAndPersonAsync(web, log);
        await OpensTheShiftAndComesBackAsync(web, log);
        await web.ShouldBeCleanAsync();
    }

    private async Task AnnaClocksInHerManagerCorrectsAndTheAdminExportsAsync(People.Company company, CancellationToken cancellationToken)
    {
        var (kitchen, version) = await Teams.CreateAsync(company, "Küche", cancellationToken);
        var anna = await Crew.HireAsync(company, "anna", kitchen, "Anna Keller", "P-1001", cancellationToken);
        var earlier = Crew.Closed(company, anna.EmployeeId, "2026-11-02T08:00:00+01:00", "2026-11-02T17:00:00+01:00");
        await Crew.InsertAsync(fixture, company, [earlier], cancellationToken);
        using var annaBrowser = await Crew.SignedInAsync(fixture, anna, cancellationToken);
        fixture.TimeSources.Answer(FakeTimeSources.ZurichNow());
        await Clocking.ClockNowAsync(new People.ClockingEmployee(annaBrowser, anna.SignInName), Clocking.In, HttpStatusCode.Created, cancellationToken);
        var (manager, _) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        using (manager)
        {
            await CorrectAsync(manager, earlier.Id.Value, cancellationToken);
        }

        using (var export = await company.Admin.GetAsync($"/api/v1/employees/{anna.EmployeeId}/data-export", cancellationToken))
        {
            export.StatusCode.ShouldBe(HttpStatusCode.OK, await export.Content.ReadAsStringAsync(cancellationToken));
        }
    }

    private static async Task FiltersByActionAndPersonAsync(WebPage web, ILocator log)
    {
        await web.Field("Aktion").SelectOptionAsync(new SelectOptionValue { Label = "Angemeldet" });
        await Expect(Row(log, "Company Admin")).ToContainTextAsync("Angemeldet");
        await Expect(Row(log, "Anna Keller")).ToContainTextAsync("Angemeldet");
        await Expect(Row(log, "Eingestempelt")).ToBeHiddenAsync();
        web.Page.Url.ShouldContain("action=auth.signed-in");

        await web.Field("Aktion").SelectOptionAsync(new SelectOptionValue { Label = "Alle Aktionen" });
        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Nur diese Person: Anna Keller", Exact = true }).First.ClickAsync();
        await Expect(web.Page.GetByText("Nur Einträge von Anna Keller.")).ToBeVisibleAsync();
        await Expect(Row(log, "Eingestempelt")).ToBeVisibleAsync();
        await Expect(Row(log, "Company Admin")).ToBeHiddenAsync();
        await Expect(Row(log, "Person mona")).ToBeHiddenAsync();
        await web.ScreenshotEveryLookAsync("admin-audit-person");
        await web.Button("Alle zeigen").ClickAsync();
        await Expect(Row(log, "Daten exportiert")).ToBeVisibleAsync();
    }

    private static async Task OpensTheShiftAndComesBackAsync(WebPage web, ILocator log)
    {
        var listed = web.Page.Url;
        await Row(log, "Schicht korrigiert").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Verlauf der Schicht" }).ClickAsync();
        await Expect(web.Page.GetByText("Grund: Beginn nachgetragen")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText(WebPage.Pattern(", von Person mona$")).First).ToBeVisibleAsync();
        await web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Zum Prüfprotokoll" }).ClickAsync();
        await Expect(Row(log, "Schicht korrigiert")).ToBeVisibleAsync();
        web.Page.Url.ShouldBe(listed);
    }

    public void Dispose() => fixture.TimeSources.Reset();

    private static ILocator Row(ILocator table, string text) =>
        table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = text }).First;

    private static async Task CorrectAsync(BrowserClient manager, Guid shift, CancellationToken cancellationToken)
    {
        var history = await manager.ReadAsync($"{ShiftsPath}/{shift}/history", cancellationToken);
        var current = history.GetProperty("shift").GetProperty("version").GetString();
        using var corrected = await ManualShifts.CorrectAsync(
            manager,
            shift,
            current,
            new { reason = "Beginn nachgetragen", start = "2026-11-02T07:30" },
            cancellationToken);
        corrected.StatusCode.ShouldBe(HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(cancellationToken));
    }
}
