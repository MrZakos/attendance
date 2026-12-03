using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class CompanySetupFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    [Fact]
    public async Task AnAdminAddsRenamesAndStaffsATeamAndATakenNameIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await Teams.CreateAsync(company, "Küche", cancellationToken);
        var anna = await Crew.HireAsync(company, "anna", null, "Anna Keller", "P-1001", cancellationToken);
        var ben = await Crew.HireAsync(company, "ben", null, "Ben Huber", "P-1002", cancellationToken);
        await using var web = await AdminPages.SignInAsync(fixture, browser, company, WebPage.Desktop, cancellationToken);
        await AdminPages.OpenTabAsync(web, "Teams");
        await Expect(web.Heading("Teams")).ToBeVisibleAsync();

        await web.Button("Team erfassen").ClickAsync();
        var add = web.Dialog("Team erfassen");
        var name = add.GetByLabel(WebPage.Label("Name"));
        await name.FillAsync("Küche");
        await Save(add).ClickAsync();
        await Expect(name).ToBeFocusedAsync();
        await Expect(name).ToHaveAccessibleDescriptionAsync("Ein anderes Team hat diesen Namen.");
        await web.ScreenshotEveryLookAsync("admin-team-taken", fullPage: false);
        await name.FillAsync("Bar");
        await Save(add).ClickAsync();
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync("Das Team Bar wurde erfasst.");

        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Umbenennen: Bar", Exact = true }).ClickAsync();
        var rename = web.Dialog("Bar umbenennen");
        await rename.GetByLabel(WebPage.Label("Name")).FillAsync("Bar und Lounge");
        await Save(rename).ClickAsync();
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync("Das Team heisst jetzt Bar und Lounge.");

        await web.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Leitung wählen: Bar und Lounge", Exact = true }).ClickAsync();
        var managers = web.Dialog("Leitung von Bar und Lounge");
        await ChooseAsync(web, managers, "Anna", "Anna Keller, P-1001");
        await ChooseAsync(web, managers, "Ben", "Ben Huber, P-1002");
        await web.ScreenshotEveryLookAsync("admin-team-managers", fullPage: false);
        await Save(managers).ClickAsync();
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync("Die Leitung von Bar und Lounge ist gespeichert.");

        var bar = web.Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "Bar und Lounge" });
        await Expect(bar).ToContainTextAsync("Anna Keller");
        await Expect(bar).ToContainTextAsync("Ben Huber");
        (await fixture.IsManagerAsync(anna.SignInName, cancellationToken)).ShouldBeTrue();
        (await fixture.IsManagerAsync(ben.SignInName, cancellationToken)).ShouldBeTrue();
        await web.ScreenshotEveryLookAsync("admin-teams");
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task AnAdminReadsThatNothingIsDeletedAndChangesTheClockOutLimitAndTheSecondStep()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await using var web = await AdminPages.SignInAsync(fixture, browser, company, WebPage.Phone, cancellationToken);
        await AdminPages.OpenTabAsync(web, "Einstellungen");
        await Expect(web.Heading("Einstellungen")).ToBeVisibleAsync();

        var limit = web.Field("Fehlendes Ausstempeln nach (Stunden)");
        await Expect(limit).ToHaveValueAsync("14");
        await Expect(web.Field("Aufbewahrung (Jahre)")).ToHaveAccessibleDescriptionAsync(
            "Nur festgehalten: Die Präsenzdaten bleiben erhalten, und nichts wird je automatisch gelöscht. 5 bis 30 Jahre.");
        await limit.FillAsync("10.5");
        await web.Page.GetByRole(AriaRole.Switch, new PageGetByRoleOptions { Name = "Personal muss einen zweiten Schritt verwenden" }).CheckAsync();
        await web.Button("Speichern").ClickAsync();
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync("Gespeichert.");
        await web.ScreenshotEveryLookAsync("admin-settings");

        var stored = await Employees.ReadAsync(company, "/api/v1/company/settings", cancellationToken);
        stored.GetProperty("missingClockOutLimitHours").GetDouble().ShouldBe(10.5);
        stored.GetProperty("requireEmployeeMfa").GetBoolean().ShouldBeTrue();
        (await fixture.AuditAsync(company.Id, "company.settings-changed", cancellationToken)).ShouldHaveSingleItem();
        await web.Page.ReloadAsync();
        await Expect(limit).ToHaveValueAsync("10.5");
        await web.ShouldBeCleanAsync();
    }

    private static ILocator Save(ILocator dialog) =>
        dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Speichern", Exact = true });

    private static async Task ChooseAsync(WebPage web, ILocator dialog, string typed, string option)
    {
        await dialog.GetByRole(AriaRole.Combobox, new LocatorGetByRoleOptions { Name = "Leitung" }).FillAsync(typed);
        await web.Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = option, Exact = true }).ClickAsync();
    }
}
