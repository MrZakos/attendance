using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class ClockFlowTests(AppHostFixture fixture, BrowserFixture browser) : IDisposable
{
    private const string ClockInPath = "/api/v1/me/clock-in";
    private const string ClockOutPath = "/api/v1/me/clock-out";

    [Fact]
    public async Task OneTapRecordsOneShiftEvenWhenTheTapRepeatsOrTheAnswerIsLost()
    {
        fixture.TimeSources.Reset();
        var signInName = await EmployeeAsync("mira", "Mira Muster");
        await using var web = await SignedInAsync(signInName, "de-CH", WebPage.Phone);

        fixture.TimeSources.Answer(Clocking.At("2026-11-30T08:00:00+01:00"));
        var clockIn = await web.Page.RunAndWaitForRequestAsync(
            () => web.Button("Einstempeln").DblClickAsync(),
            request => request.Url.EndsWith(ClockInPath, StringComparison.Ordinal));
        var clockInBodies = await web.BodiesSentAsync("POST", ClockInPath);
        clockInBodies.ShouldNotBeEmpty();
        clockInBodies.ShouldAllBe(body => body.Length == 0);
        (await clockIn.HeaderValueAsync("idempotency-key")).ShouldNotBeNullOrWhiteSpace();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Um 08:00 eingestempelt.");
        await Expect(web.Page.GetByText(WebPage.Pattern(@"^Seit 08:00, Zeit von time\.(?:now|foo)$"))).ToBeVisibleAsync();

        fixture.TimeSources.Answer(Clocking.At("2026-11-30T16:30:00+01:00"));
        var keys = new List<string>();
        var answers = 0;
        await web.Page.RouteAsync($"**{ClockOutPath}", async route =>
        {
            keys.Add(await route.Request.HeaderValueAsync("idempotency-key") ?? string.Empty);
            if (Interlocked.Increment(ref answers) == 1)
            {
                await route.FetchAsync();
                await route.AbortAsync("failed");
                return;
            }

            await route.ContinueAsync();
        });
        await web.Page.RouteAsync("**/api/v1/me/status", async route =>
        {
            if (Volatile.Read(ref answers) == 1)
            {
                await route.AbortAsync("failed");
                return;
            }

            await route.ContinueAsync();
        });

        await web.Button("Ausstempeln").ClickAsync();
        await Expect(web.Page.GetByText("Versuchen Sie es nochmals: Eine Stempelung, die schon angekommen ist, wird nie doppelt erfasst.")).ToBeVisibleAsync();
        await web.Button("Ausstempeln").ClickAsync();

        await Expect(web.Page.Locator("output")).ToHaveTextAsync("Um 16:30 ausgestempelt. Diese Schicht: 8:30 h.");
        keys.Count.ShouldBe(2);
        keys[1].ShouldBe(keys[0]);
        var shifts = await fixture.ShiftsAsync(signInName, TestContext.Current.CancellationToken);
        shifts.ShouldHaveSingleItem()[2].ShouldBe(TimeSpan.FromMinutes(510).Ticks);
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task WithoutATimeServiceNothingIsRecordedAndTheSameTapWorksLater()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        fixture.TimeSources.Reset();
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var signInName = await EmployeeAsync(company, "nora", "Nora Muster");
        await using var web = await SignedInAsync(signInName, "de-CH", WebPage.Phone);
        fixture.TimeSources.Script(FakeTimeSources.TimeNow, status: 500);
        fixture.TimeSources.Script(FakeTimeSources.TimeFoo, status: 500);

        var refused = await web.Page.RunAndWaitForRequestAsync(
            () => web.Button("Einstempeln").ClickAsync(),
            request => request.Url.EndsWith(ClockInPath, StringComparison.Ordinal));
        await Expect(web.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Der Zeitdienst ist nicht erreichbar, deshalb wurde nichts erfasst.");
        await Expect(web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = WebPage.Pattern(@"^Nochmals in \d s$") })).ToBeDisabledAsync();
        await web.ScreenshotAsync("clock-unavailable");
        (await fixture.ShiftsAsync(signInName, cancellationToken)).ShouldBeEmpty();
        (await fixture.AuditAsync(company.Id, "clock.refused", cancellationToken)).ShouldHaveSingleItem();

        fixture.TimeSources.Reset();
        await Expect(web.Button("Einstempeln")).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15_000 });
        var retried = await web.Page.RunAndWaitForRequestAsync(
            () => web.Button("Einstempeln").ClickAsync(),
            request => request.Url.EndsWith(ClockInPath, StringComparison.Ordinal));

        await Expect(web.Heading("Eingestempelt")).ToBeVisibleAsync();
        (await retried.HeaderValueAsync("idempotency-key")).ShouldBe(await refused.HeaderValueAsync("idempotency-key"));
        (await fixture.ShiftsAsync(signInName, cancellationToken)).ShouldHaveSingleItem();
        await web.ScreenshotEveryLookAsync("clock-in");
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task AClockOutPastTheLimitIsRefusedAndTheShiftShowsAsMissingItsClockOut()
    {
        fixture.TimeSources.Reset();
        var signInName = await EmployeeAsync("lea", "Lea Muster");
        await using var web = await SignedInAsync(signInName, "de-CH", WebPage.Desktop);

        await ClockAsync(web, "Einstempeln", "2026-11-30T08:00:00+01:00", "Um 08:00 eingestempelt.");
        await ClockAsync(web, "Ausstempeln", "2026-11-30T16:30:00+01:00", "Um 16:30 ausgestempelt. Diese Schicht: 8:30 h.");
        await ClockAsync(web, "Einstempeln", "2026-12-01T07:00:00+01:00", "Um 07:00 eingestempelt.");
        fixture.TimeSources.Answer(Clocking.At("2026-12-01T22:00:00+01:00"));
        await web.Button("Ausstempeln").ClickAsync();

        await Expect(web.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("deshalb wurde die Ausstempelung nicht erfasst");
        await Expect(web.Heading("Fehlende Ausstempelungen")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("Eingestempelt am 01.12.2026, 07:00")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("clock-flagged");

        await web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Verlauf der Schicht vom 01.12.2026" }).ClickAsync();
        await Expect(web.Heading("Schicht vom Dienstag, 1. Dezember 2026")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText(WebPage.Pattern(@"^Einstempeln 07:00, Zeit von time\.(?:now|foo)$"))).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("shift-history");

        foreach (var view in new[] { "day", "month", "week" })
        {
            await web.Page.GotoAsync($"/timesheet?view={view}&date=2026-11-30");
            await Expect(Total(web)).ToContainTextAsync("8:30 h");
        }

        await Expect(web.Page.GetByText("08:00 – 16:30")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("07:00 – ohne Ausstempelung")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("Ausstempelung fehlt")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("timesheet");

        await web.Page.GotoAsync("/timesheet?date=2026-11-30");
        var november = web.Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "November 2026" });
        await Expect(november.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { NameRegex = WebPage.Pattern(@"^Montag, 30\. November\W+8:30 h$") }))
            .ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(web.Page.GetByText("08:00 – 16:30")).ToBeVisibleAsync();

        await web.Page.GotoAsync("/timesheet?date=2026-12-02");
        var december = web.Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Dezember 2026" });
        var flagged = december.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { NameRegex = WebPage.Pattern(@"^Dienstag, 1\. Dezember\W+Ausstempelung fehlt$") });
        await Expect(flagged).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(december.GetByRole(AriaRole.Button)).ToHaveCountAsync(31);
        await web.ScreenshotEveryLookAsync("timesheet-month");

        await flagged.ClickAsync();
        await Expect(flagged).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(web.Page.GetByText("07:00 – ohne Ausstempelung")).ToBeVisibleAsync();
        await Expect(web.Page).ToHaveURLAsync(WebPage.Pattern(@"/timesheet\?view=month&date=2026-12-01$"));
        await web.ShouldBeCleanAsync();
    }

    public void Dispose() => fixture.TimeSources.Reset();

    private static ILocator Total(WebPage web) =>
        web.Page.Locator(".MuiCard-root", new PageLocatorOptions { Has = web.Page.GetByText("Total", new PageGetByTextOptions { Exact = true }) });

    private async Task ClockAsync(WebPage web, string button, string localTime, string announced)
    {
        fixture.TimeSources.Answer(Clocking.At(localTime));
        await web.Button(button).ClickAsync();
        await Expect(web.Page.Locator("output")).ToHaveTextAsync(announced);
    }

    private async Task<string> EmployeeAsync(string localName, string displayName)
    {
        var company = await People.CompanyWithAdminAsync(fixture, TestContext.Current.CancellationToken);
        return await EmployeeAsync(company, localName, displayName);
    }

    private async Task<string> EmployeeAsync(People.Company company, string localName, string displayName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var hired = await People.HiredEmployeeAsync(company, localName, displayName, cancellationToken);
        using var activation = fixture.NewBrowser();
        await activation.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        return hired.SignInName;
    }

    private async Task<WebPage> SignedInAsync(string signInName, string locale, string device)
    {
        var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, locale, device);
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(signInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(web.Heading("Stempeln")).ToBeVisibleAsync();
        await Expect(web.Heading("Ausgestempelt")).ToBeVisibleAsync();
        return web;
    }
}
