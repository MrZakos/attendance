using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class TeamFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    private const string ShiftsPath = "/api/v1/attendance/shifts";
    private const string OctoberWeek = "/team/shifts?view=week&date=2026-10-20";
    private const string BerlinTime = "Europe/Berlin";

    [Fact]
    public async Task AManagerSeesWhoIsInAndFindsShiftsByTeamPersonAndMark()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var team = await TeamAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        await Crew.InsertAsync(
            fixture,
            team.Company,
            [
                Crew.Open(team.Company, team.Anna.EmployeeId, Moment(now.AddHours(-3))),
                Crew.Open(team.Company, team.Ben.EmployeeId, Moment(now.AddMinutes(-95))),
                Crew.Closed(team.Company, team.Anna.EmployeeId, "2026-10-20T08:00:00+02:00", "2026-10-20T17:00:00+02:00"),
                Crew.Closed(team.Company, team.Ben.EmployeeId, "2026-10-21T08:30:00+02:00", "2026-10-21T16:30:00+02:00"),
                Crew.Flagged(team.Company, team.Lea.EmployeeId, "2026-10-22T07:00:00+02:00"),
            ],
            cancellationToken);
        await using var web = await ManagerPageAsync(team, WebPage.Phone, cancellationToken);

        await web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Team", Exact = true }).ClickAsync();
        await Expect(web.Heading("Jetzt anwesend")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("2 Personen eingestempelt")).ToBeVisibleAsync();
        await Expect(web.Heading("Anna Keller")).ToBeVisibleAsync();
        await Expect(web.Heading("Ben Huber")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("team-presence");
        await web.Field("Team").SelectOptionAsync(new SelectOptionValue { Label = "Service" });
        await Expect(web.Page.GetByText("Zurzeit ist niemand eingestempelt.")).ToBeVisibleAsync();

        await web.Page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = "Schichten", Exact = true }).ClickAsync();
        await Expect(web.Heading("Schichten des Teams")).ToBeVisibleAsync();
        await web.Page.GotoAsync(OctoberWeek);
        await Expect(web.Field("Team").Locator("option:checked")).ToHaveTextAsync("Alle Teams");
        await Expect(web.Heading("Lea Frei")).ToBeVisibleAsync();
        await Expect(web.Heading("Anna Keller")).ToBeVisibleAsync();
        await Expect(web.Heading("Ben Huber")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("team-shifts");

        await web.Field("Markierung").SelectOptionAsync(new SelectOptionValue { Label = "Ausstempelung fehlt" });
        await Expect(web.Heading("Anna Keller")).ToBeHiddenAsync();
        await Expect(web.Heading("Lea Frei")).ToBeVisibleAsync();
        await web.Field("Team").SelectOptionAsync(new SelectOptionValue { Label = "Küche" });
        await Expect(web.Page.GetByText("Keine Schichten in diesem Zeitraum.")).ToBeVisibleAsync();
        await web.Field("Markierung").SelectOptionAsync(new SelectOptionValue { Label = "Alle Schichten" });
        await web.Field("Person").SelectOptionAsync(new SelectOptionValue { Label = "Ben Huber, P-1002" });
        await Expect(web.Heading("Ben Huber")).ToBeVisibleAsync();
        await Expect(web.Heading("Anna Keller")).ToBeHiddenAsync();
        web.Page.Url.ShouldContain($"person={team.Ben.EmployeeId}");
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task AManagerAddsCorrectsAndVoidsShiftsWithReasonsAndTheEmployeeSeesTheOriginals()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var team = await TeamAsync(cancellationToken);
        var annaShift = Crew.Closed(team.Company, team.Anna.EmployeeId, "2026-10-20T08:00:00+02:00", "2026-10-20T17:00:00+02:00");
        await Crew.InsertAsync(
            fixture,
            team.Company,
            [
                annaShift,
                Crew.Closed(team.Company, team.Ben.EmployeeId, "2026-10-21T08:30:00+02:00", "2026-10-21T16:30:00+02:00"),
                Crew.Closed(team.Company, team.Ben.EmployeeId, "2026-10-22T08:30:00+02:00", "2026-10-22T12:00:00+02:00"),
            ],
            cancellationToken);
        await using var web = await ManagerPageAsync(team, WebPage.Desktop, cancellationToken);
        await web.Page.GotoAsync(OctoberWeek);
        await Expect(web.Heading("Schichten des Teams")).ToBeVisibleAsync();

        await AddsAShiftAsync(web, team, cancellationToken);
        await CorrectsAShiftSomeoneChangesMeanwhileAsync(web, team, annaShift.Id.Value, cancellationToken);
        await VoidsAShiftAsync(web);
        await web.ShouldBeCleanAsync();
        await TheEmployeeSeesTheOriginalsAsync(team, cancellationToken);
    }

    private async Task AddsAShiftAsync(WebPage web, TeamSetup team, CancellationToken cancellationToken)
    {
        await web.Button("Schicht erfassen").ClickAsync();
        var add = web.Dialog("Schicht erfassen");
        await add.GetByLabel(WebPage.Label("Person")).FillAsync("Lea");
        await web.Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { NameRegex = WebPage.Pattern("^Lea Frei, ") }).ClickAsync();
        await add.GetByLabel(WebPage.Label("Beginn")).FillAsync("2026-10-23T09:00");
        await add.GetByLabel(WebPage.Label("Ende")).FillAsync("2026-10-23T13:30");
        await add.GetByLabel(WebPage.Label("Grund")).FillAsync("Stempeln vergessen");
        await web.ScreenshotEveryLookAsync("team-add", fullPage: false);
        var added = await web.Page.RunAndWaitForRequestAsync(
            () => add.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync(),
            request => string.Equals(request.Method, "POST", StringComparison.Ordinal) && request.Url.EndsWith(ShiftsPath, StringComparison.Ordinal));
        (await added.HeaderValueAsync("idempotency-key")).ShouldNotBeNullOrWhiteSpace();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Schicht erfasst.");
        (await fixture.ShiftsAsync(team.Lea.SignInName, cancellationToken)).ShouldHaveSingleItem()[2].ShouldBe(TimeSpan.FromMinutes(270).Ticks);
    }

    private static async Task CorrectsAShiftSomeoneChangesMeanwhileAsync(WebPage web, TeamSetup team, Guid shift, CancellationToken cancellationToken)
    {
        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = WebPage.Pattern("^Schicht von Anna Keller am .* korrigieren$") }).ClickAsync();
        var correct = web.Dialog("Schicht korrigieren");
        await Expect(correct.GetByLabel(WebPage.Label("Beginn"))).ToHaveValueAsync("2026-10-20T08:00");
        await correct.GetByLabel(WebPage.Label("Ende")).FillAsync("2026-10-20T16:30");
        await correct.GetByLabel(WebPage.Label("Grund")).FillAsync("Früher gegangen, Arzttermin");
        await CorrectThroughTheApiAsync(team, shift, cancellationToken);
        var stale = await web.Page.RunAndWaitForResponseAsync(
            () => correct.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync(),
            response => string.Equals(response.Request.Method, "PATCH", StringComparison.Ordinal));
        stale.Status.ShouldBe(412);
        await Expect(correct.GetByText(WebPage.Pattern(@"^Diese Schicht wurde geändert, seit sie geladen wurde\."))).ToBeVisibleAsync();
        await Expect(correct.GetByText("Aktuell: 07:30 – 17:00")).ToBeVisibleAsync();
        await Expect(correct.GetByLabel(WebPage.Label("Beginn"))).ToHaveValueAsync("2026-10-20T07:30");
        await Expect(correct.GetByLabel(WebPage.Label("Ende"))).ToHaveValueAsync("2026-10-20T16:30");
        await web.ScreenshotEveryLookAsync("team-correct-stale", fullPage: false);
        var corrected = await web.Page.RunAndWaitForRequestAsync(
            () => correct.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync(),
            request => string.Equals(request.Method, "PATCH", StringComparison.Ordinal));
        string.Equals(await corrected.HeaderValueAsync("if-match"), await stale.Request.HeaderValueAsync("if-match"), StringComparison.Ordinal).ShouldBeFalse();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Schicht korrigiert.");
    }

    private static async Task VoidsAShiftAsync(WebPage web)
    {
        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = WebPage.Pattern("^Schicht von Ben Huber am .*12:00 stornieren$") }).ClickAsync();
        var voiding = web.Dialog("Schicht stornieren");
        await voiding.GetByLabel(WebPage.Label("Grund")).FillAsync("Doppelt erfasst");
        await web.ScreenshotEveryLookAsync("team-void", fullPage: false);
        await voiding.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Schicht stornieren" }).ClickAsync();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Schicht storniert.");
        var table = web.Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Schichten des Teams" });
        await Expect(table.GetByText("Storniert", new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await Expect(table.GetByText("Korrigiert", new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await Expect(table.GetByText("Von Hand erfasst", new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("team-shifts-edited");
    }

    private async Task TheEmployeeSeesTheOriginalsAsync(TeamSetup team, CancellationToken cancellationToken)
    {
        await using var employee = await EmployeePageAsync(team.Anna, cancellationToken);
        await employee.Page.GotoAsync("/timesheet?view=week&date=2026-10-20");
        await employee.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { NameRegex = WebPage.Pattern("^Verlauf der Schicht vom ") }).ClickAsync();
        await Expect(employee.Page.GetByText("Grund: Früher gegangen, Arzttermin")).ToBeVisibleAsync();
        await Expect(employee.Page.GetByText("Grund: Beginn nachgetragen")).ToBeVisibleAsync();
        await Expect(employee.Page.GetByText(WebPage.Pattern(@"^Vorher: 20\.10\.2026, 08:00 – 17:00$"))).ToBeVisibleAsync();
        await Expect(employee.Page.GetByText(WebPage.Pattern(@"^Nachher: 20\.10\.2026, 07:30 – 16:30$"))).ToBeVisibleAsync();
        await Expect(employee.Page.GetByText(WebPage.Pattern(", von Mona Weber$")).First).ToBeVisibleAsync();
        await employee.ScreenshotEveryLookAsync("shift-history-corrected");
        await employee.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task ATimeInTheRepeatedAutumnHourAsksWhichOneIsMeantAndASkippedSpringTimeIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var team = await TeamAsync(cancellationToken);
        await using var web = await ManagerPageAsync(team, WebPage.Phone, BerlinTime, cancellationToken);
        await web.Page.GotoAsync("/team/shifts?view=week&date=2026-10-25");
        await Expect(web.Heading("Schichten des Teams")).ToBeVisibleAsync();

        var add = await AddDialogAsync(web, "Anna", "2026-10-25T02:30", "2026-10-25T06:00", "Nachtschicht nachgetragen");
        await add.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync();
        var choice = add.GetByRole(AriaRole.Radiogroup, new LocatorGetByRoleOptions
        {
            Name = "In dieser Nacht wurden die Uhren zurückgestellt, deshalb gab es 02:30 zweimal. Welche Zeit ist gemeint?",
        });
        await Expect(choice.GetByLabel("Das erste Mal 02:30 (UTC+02:00)")).ToBeVisibleAsync();
        await Expect(choice.GetByLabel("Das zweite Mal 02:30 (UTC+01:00)")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("team-add-twice", fullPage: false);
        await choice.GetByLabel("Das zweite Mal 02:30 (UTC+01:00)").CheckAsync();
        await add.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Schicht erfasst.");
        (await StartsSentAsync(web)).ShouldBe(["2026-10-25T02:30", "2026-10-25T02:30+01:00"]);
        await Expect(web.Page.GetByText(WebPage.Pattern("02:30 GMT\\+1"))).ToBeVisibleAsync();
        (await fixture.ShiftsAsync(team.Anna.SignInName, cancellationToken)).ShouldHaveSingleItem()[2].ShouldBe(TimeSpan.FromMinutes(210).Ticks);

        add = await AddDialogAsync(web, "Anna", "2026-03-29T02:30", "2026-03-29T06:00", "Nachtschicht nachgetragen");
        await add.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern" }).ClickAsync();
        await Expect(add.GetByText("Diese Zeit gibt es an diesem Tag nicht: Die Uhren wurden vorgestellt.")).ToBeVisibleAsync();
        await Expect(add.GetByLabel(WebPage.Label("Beginn"))).ToBeFocusedAsync();
        (await StartsSentAsync(web))[^1].ShouldBe("2026-03-29T02:30");
        await web.ScreenshotAsync("team-add-skipped", fullPage: false);
        (await fixture.ShiftsAsync(team.Anna.SignInName, cancellationToken)).Count.ShouldBe(1);
        await web.ShouldBeCleanAsync();
    }

    private static string Moment(DateTimeOffset moment) => moment.ToString("O", CultureInfo.InvariantCulture);

    private static async Task<List<string?>> StartsSentAsync(WebPage web) =>
        [.. (await web.BodiesSentAsync("POST", ShiftsPath)).Select(body => JsonElement.Parse(body).GetProperty("start").GetString())];

    private static async Task<ILocator> AddDialogAsync(WebPage web, string person, string start, string end, string reason)
    {
        await web.Button("Schicht erfassen").ClickAsync();
        var add = web.Dialog("Schicht erfassen");
        await add.GetByLabel(WebPage.Label("Person")).FillAsync(person);
        await web.Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { NameRegex = WebPage.Pattern($"^{person} ") }).ClickAsync();
        await add.GetByLabel(WebPage.Label("Beginn")).FillAsync(start);
        await add.GetByLabel(WebPage.Label("Ende")).FillAsync(end);
        await add.GetByLabel(WebPage.Label("Grund")).FillAsync(reason);
        return add;
    }

    private static async Task CorrectThroughTheApiAsync(TeamSetup team, Guid shift, CancellationToken cancellationToken)
    {
        using var history = await team.Manager.GetAsync($"{ShiftsPath}/{shift}/history", cancellationToken);
        history.StatusCode.ShouldBe(HttpStatusCode.OK, await history.Content.ReadAsStringAsync(cancellationToken));
        var version = (await history.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("shift").GetProperty("version").GetString();
        using var changed = await team.Manager.SendAsync(
            HttpMethod.Patch,
            $"{ShiftsPath}/{shift}",
            new { reason = "Beginn nachgetragen", start = "2026-10-20T07:30" },
            cancellationToken,
            ifMatch: $"\"{version}\"",
            idempotencyKey: Guid.NewGuid());
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task<TeamSetup> TeamAsync(CancellationToken cancellationToken)
    {
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, kitchenVersion) = await Teams.CreateAsync(company, "Küche", cancellationToken);
        var (service, serviceVersion) = await Teams.CreateAsync(company, "Service", cancellationToken);
        var anna = await Crew.HireAsync(company, "anna", kitchen, "Anna Keller", "P-1001", cancellationToken);
        var ben = await Crew.HireAsync(company, "ben", kitchen, "Ben Huber", "P-1002", cancellationToken);
        var lea = await Crew.HireAsync(company, "lea", service, "Lea Frei", "P-1003", cancellationToken);
        var mona = await Crew.HireAsync(company, "mona", null, "Mona Weber", "P-1000", cancellationToken);
        foreach (var (team, version) in new[] { (kitchen, kitchenVersion), (service, serviceVersion) })
        {
            using var assigned = await Teams.SetManagersAsync(company, team, version, [mona.EmployeeId], cancellationToken);
            assigned.StatusCode.ShouldBe(HttpStatusCode.OK, await assigned.Content.ReadAsStringAsync(cancellationToken));
        }

        var manager = fixture.NewBrowser();
        await manager.ActivateAsync(mona.SignInName, mona.Code, People.Password, cancellationToken);
        (await manager.SignInAsync(mona.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
        await manager.EnrolAuthenticatorAsync(cancellationToken);
        return new TeamSetup(company, anna, ben, lea, mona, manager);
    }

    private Task<WebPage> ManagerPageAsync(TeamSetup team, string device, CancellationToken cancellationToken) =>
        ManagerPageAsync(team, device, WebPage.BrowserTimeZone, cancellationToken);

    private async Task<WebPage> ManagerPageAsync(TeamSetup team, string device, string timeZone, CancellationToken cancellationToken)
    {
        var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", device, timeZone);
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(team.Mona.SignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await web.Field("Code").FillAsync(await team.Manager.UnusedCodeAsync(cancellationToken));
        await web.Button("Bestätigen").ClickAsync();
        await Expect(web.Heading("Stempeln")).ToBeVisibleAsync();
        return web;
    }

    private async Task<WebPage> EmployeePageAsync(Crew.Hired hired, CancellationToken cancellationToken)
    {
        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        }

        var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(hired.SignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(web.Heading("Stempeln")).ToBeVisibleAsync();
        return web;
    }

    private sealed record TeamSetup(People.Company Company, Crew.Hired Anna, Crew.Hired Ben, Crew.Hired Lea, Crew.Hired Mona, BrowserClient Manager);
}
