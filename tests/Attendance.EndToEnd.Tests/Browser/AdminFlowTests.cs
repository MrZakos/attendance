using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class AdminFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    private const string NewPassword = $"{People.Password}-Reset";

    [Fact]
    public async Task AnAdminAddsAnEmployeeWithTheCodeShownOnceAndDeactivationEndsTheirAccessButKeepsTheRecords()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Küche", cancellationToken);
        await Crew.HireAsync(company, "anna", kitchen, "Anna Keller", "P-1001", cancellationToken);
        await using var web = await AdminPageAsync(company, WebPage.Desktop, cancellationToken);
        await Expect(Link(web, "Anna Keller")).ToBeVisibleAsync();

        var (signInName, code) = await AddsAnEmployeeAsync(web, company);

        using var mia = fixture.NewBrowser();
        await mia.ActivateAsync(signInName, code, People.Password, cancellationToken);
        (await mia.SignInAsync(signInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);

        await Link(web, "Mia Brunner").ClickAsync();
        await Expect(web.Heading("Mia Brunner")).ToBeVisibleAsync();
        var miaId = Guid.Parse(new Uri(web.Page.Url).Segments[^1]);
        await Crew.InsertAsync(
            fixture,
            company,
            [Crew.Closed(company, miaId, "2026-11-02T08:00:00+01:00", "2026-11-02T12:00:00+01:00")],
            cancellationToken);
        await web.ScreenshotEveryLookAsync("admin-employee");

        await web.Button("Deaktivieren").ClickAsync();
        await web.Dialog("Mia Brunner deaktivieren?")
            .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Deaktivieren", Exact = true })
            .ClickAsync();
        await Expect(web.Page.GetByText("Mia Brunner ist deaktiviert.")).ToBeVisibleAsync();
        await Expect(web.Button("Reaktivieren")).ToBeVisibleAsync();
        using (var status = await mia.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var again = fixture.NewBrowser())
        {
            (await RefusalAsync(again, signInName, People.Password, cancellationToken)).ShouldBe((HttpStatusCode.Forbidden, "account-inactive"));
        }

        await ExportsTheRecordsAsync(web, company, cancellationToken);

        await web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Zurück zum Personal" }).ClickAsync();
        await web.Field("Status").SelectOptionAsync(new SelectOptionValue { Label = "Deaktiviert" });
        await Expect(Link(web, "Anna Keller")).ToBeHiddenAsync();
        await Expect(Link(web, "Mia Brunner")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task AnAdminSeesWhyAnImportWasRejectedThenImportsPeopleWhoseCodesWork()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await Teams.CreateAsync(company, "Küche", cancellationToken);
        await using var web = await AdminPageAsync(company, WebPage.Desktop, cancellationToken);
        await web.Page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = "Import", Exact = true }).ClickAsync();
        await Expect(web.Heading("Personal importieren")).ToBeVisibleAsync();

        var template = await web.Page.RunAndWaitForDownloadAsync(() => web.Button("Vorlage herunterladen").ClickAsync());
        (await File.ReadAllBytesAsync(await template.PathAsync(), cancellationToken))
            .ShouldBe([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("personnelNumber;displayName;localName;team\r\n")]);

        await ChooseAsync(web, "personnelNumber;displayName;localName;team\r\nP-3001;Noah Graf;noah;Bar\r\nP-3001;Lina Roth;lina;Küche\r\n");
        await web.Button("Importieren").ClickAsync();
        var report = web.Page.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = "Es wurde nichts importiert." });
        await Expect(report).ToBeVisibleAsync();
        await Expect(report.GetByRole(AriaRole.Listitem)).ToHaveTextAsync(["Zeile 2: Team gibt es nicht", "Zeile 3: Personalnummer kommt in der Datei zweimal vor"]);
        await Expect(web.Page.GetByText("Diese Teams gibt es noch nicht: Bar. Erstellen Sie sie zuerst oder entfernen Sie sie aus der Datei.")).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("admin-import-rejected");

        await ChooseAsync(web, "personnelNumber,displayName,localName,team\r\nP-3001,Noah Graf,noah,\r\nP-3002,Lina Roth,lina,Küche\r\n");
        await web.Button("Importieren").ClickAsync();
        await Expect(web.Page.GetByText("2 erfasst, 0 unverändert, 0 nicht erfasst.")).ToBeVisibleAsync();
        var lina = web.Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = $"lina@{company.Code}" });
        await Expect(lina).ToContainTextAsync("Erfasst");
        var code = await lina.GetByRole(AriaRole.Cell).Nth(4).InnerTextAsync();
        await web.ScreenshotEveryLookAsync("admin-import-result");

        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync($"lina@{company.Code}", code, People.Password, cancellationToken);
            (await activation.SignInAsync($"lina@{company.Code}", People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        }

        await web.Page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = "Personal", Exact = true }).ClickAsync();
        await web.Field("Team").SelectOptionAsync(new SelectOptionValue { Label = "Küche" });
        await Expect(Link(web, "Noah Graf")).ToBeHiddenAsync();
        await Expect(Link(web, "Lina Roth")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task APasswordResetGivesANewCodeAndTheOldPasswordStopsWorking()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var ben = await Crew.HireAsync(company, "ben", null, "Ben Huber", "P-1002", cancellationToken);
        using var benBrowser = await Crew.SignedInAsync(fixture, ben, cancellationToken);
        await using var web = await AdminPageAsync(company, WebPage.Phone, cancellationToken);

        await Link(web, "Ben Huber").ClickAsync();
        await Expect(web.Heading("Ben Huber")).ToBeVisibleAsync();
        await web.Button("Passwort zurücksetzen").ClickAsync();
        var confirm = web.Dialog("Passwort von Ben Huber zurücksetzen?");
        await Expect(confirm).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("admin-reset-password", fullPage: false);
        await confirm.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Zurücksetzen", Exact = true }).ClickAsync();

        var details = web.Dialog("Die neuen Angaben weitergeben");
        await Expect(details).ToBeVisibleAsync();
        var shown = await details.Locator("dd").AllInnerTextsAsync();
        shown[0].ShouldBe(ben.SignInName);
        await web.ScreenshotEveryLookAsync("admin-reset-code", fullPage: false);
        await details.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Fertig", Exact = true }).ClickAsync();
        await Expect(details).ToBeHiddenAsync();
        await Expect(web.Page.GetByText(shown[1])).ToHaveCountAsync(0);

        using (var status = await benBrowser.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var old = fixture.NewBrowser())
        {
            (await RefusalAsync(old, ben.SignInName, People.Password, cancellationToken)).ShouldBe((HttpStatusCode.Unauthorized, "invalid-credentials"));
        }

        using var renewed = fixture.NewBrowser();
        await renewed.ActivateAsync(ben.SignInName, shown[1], NewPassword, cancellationToken);
        (await renewed.SignInAsync(ben.SignInName, NewPassword, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        await web.ShouldBeCleanAsync();
    }

    private static async Task<(string SignInName, string Code)> AddsAnEmployeeAsync(WebPage web, People.Company company)
    {
        await web.Button("Person erfassen").ClickAsync();
        var add = web.Dialog("Person erfassen");
        await add.GetByLabel(WebPage.Label("Personalnummer")).FillAsync("P-2001");
        await add.GetByLabel(WebPage.Label("Name")).FillAsync("Mia Brunner");
        await add.GetByLabel(WebPage.Label("Anmeldename")).FillAsync("mia");
        await add.GetByLabel(WebPage.Label("Team")).SelectOptionAsync(new SelectOptionValue { Label = "Küche" });
        await web.ScreenshotEveryLookAsync("admin-employee-add", fullPage: false);
        await add.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Erfassen", Exact = true }).ClickAsync();

        var details = web.Dialog("Diese Angaben weitergeben");
        await Expect(details).ToBeVisibleAsync();
        var shown = await details.Locator("dd").AllInnerTextsAsync();
        shown[0].ShouldBe($"mia@{company.Code}");
        var code = shown[1];
        await web.ScreenshotEveryLookAsync("admin-employee-code", fullPage: false);
        await details.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Fertig", Exact = true }).ClickAsync();
        await Expect(web.Page.GetByText("Mia Brunner wurde erfasst.")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText(code)).ToHaveCountAsync(0);
        await Expect(web.Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "Mia Brunner" }))
            .ToContainTextAsync("Noch nicht aktiviert");
        await web.ScreenshotEveryLookAsync("admin-employees");
        return (shown[0], code);
    }

    private async Task ExportsTheRecordsAsync(WebPage web, People.Company company, CancellationToken cancellationToken)
    {
        var download = await web.Page.RunAndWaitForDownloadAsync(() => web.Button("Herunterladen").ClickAsync());
        download.SuggestedFilename.ShouldMatch(@"^employee-data-P-2001-\d{4}-\d{2}-\d{2}\.json$");
        using var export = JsonDocument.Parse(await File.ReadAllTextAsync(await download.PathAsync(), cancellationToken));
        var employee = export.RootElement.GetProperty("employee");
        employee.GetProperty("personnelNumber").GetString().ShouldBe("P-2001");
        employee.GetProperty("status").GetString().ShouldBe("Inactive");
        export.RootElement.GetProperty("shifts").GetArrayLength().ShouldBe(1);
        (await fixture.AuditAsync(company.Id, "employee.data-exported", cancellationToken)).Count.ShouldBe(1);
    }

    private static ILocator Link(WebPage web, string name) =>
        web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = name, Exact = true });

    private static Task ChooseAsync(WebPage web, string csv) =>
        web.Page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
        {
            Name = "personal.csv",
            MimeType = "text/csv",
            Buffer = Encoding.UTF8.GetBytes(csv),
        });

    private static async Task<(HttpStatusCode Status, string? Code)> RefusalAsync(
        BrowserClient client,
        string signInName,
        string password,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostAsync("/auth/sign-in", new { signInName, password }, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return (response.StatusCode, body.TryGetProperty("code", out var code) ? code.GetString() : null);
    }

    private async Task<WebPage> AdminPageAsync(People.Company company, string device, CancellationToken cancellationToken)
    {
        var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", device);
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(company.AdminSignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await web.Field("Code").FillAsync(await company.Admin.UnusedCodeAsync(cancellationToken));
        await web.Button("Bestätigen").ClickAsync();
        await Expect(web.Heading("Personal")).ToBeVisibleAsync();
        return web;
    }
}
