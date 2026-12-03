using Attendance.Infrastructure.Accounts;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class OperatorFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    private const string AdminName = "Chef Muster";

    [Fact]
    public async Task AnOperatorsNewCompanyGetsAnAdminWhoActivatesEnrolsAndCanUseARecoveryCode()
    {
        var code = $"b{Guid.NewGuid():N}"[..12];
        var invitation = await InviteTheAdminOfANewCompanyAsync($"Bau {code}", code);
        invitation.SignInName.ShouldBe($"chef@{code}");

        await using var admin = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);
        await ActivateAsync(admin, invitation);
        var recoveryCodes = await EnrolAnAuthenticatorAsync(admin, invitation.SignInName);

        await admin.Button($"Konto von {AdminName}").ClickAsync();
        await admin.Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Abmelden" }).ClickAsync();
        await admin.SignInAsync(invitation.SignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(admin.Heading("Code aus Ihrer Authenticator-App eingeben")).ToBeVisibleAsync();
        await admin.ScreenshotEveryLookAsync("sign-in-code");
        await admin.Button("Stattdessen einen Wiederherstellungscode verwenden").ClickAsync();
        await admin.Field("Wiederherstellungscode").FillAsync(recoveryCodes[0]);
        await admin.Button("Bestätigen").ClickAsync();
        await Expect(admin.Heading($"Willkommen, {AdminName}")).ToBeVisibleAsync();

        await admin.Page.GotoAsync("/account");
        await Expect(admin.Page.GetByText("Noch 9 Wiederherstellungscodes.")).ToBeVisibleAsync();
        await admin.ScreenshotEveryLookAsync("account");
        await admin.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task ASuspendedCompanyCannotSignInUntilTheOperatorResumesIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyName = $"Pause {Guid.NewGuid():N}"[..18];
        var company = await People.CompanyWithAdminAsync(fixture, companyName, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "pausing", "Pausing Person", cancellationToken);
        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        }

        await using var platform = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Desktop);
        await SignInAsTheOperatorAsync(platform);
        await ChangeStatusAsync(platform, "Sperren", companyName, "Entsperren");

        await using var employee = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);
        await employee.Page.GotoAsync("/sign-in");
        await employee.SignInAsync(hired.SignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(employee.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Der Zugang Ihrer Firma ist gesperrt.");

        await ChangeStatusAsync(platform, "Entsperren", companyName, "Sperren");
        await employee.SignInAsync(hired.SignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(employee.Heading("Willkommen, Pausing Person")).ToBeVisibleAsync();
        await platform.ShouldBeCleanAsync();
        await employee.ShouldBeCleanAsync();
    }

    private static async Task ChangeStatusAsync(WebPage platform, string action, string companyName, string next)
    {
        await platform.Button($"{action}: {companyName}").ClickAsync();
        var confirmation = platform.Dialog($"{companyName} {action.ToLowerInvariant()}?");
        await confirmation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = action, Exact = true }).ClickAsync();
        await Expect(platform.Button($"{next}: {companyName}")).ToBeVisibleAsync();
    }

    private static async Task ActivateAsync(WebPage admin, People.IssuedAccount invitation)
    {
        await admin.Page.GotoAsync("/activate");
        await admin.Field("Anmeldename").FillAsync(invitation.SignInName);
        await admin.Field("Aktivierungscode").FillAsync(invitation.Code);
        await admin.Field("Neues Passwort").FillAsync(People.Password);
        await admin.Field("Passwort wiederholen").FillAsync(People.Password);
        await admin.ScreenshotEveryLookAsync("activate");
        await admin.Button("Aktivieren").ClickAsync();
        await Expect(admin.Page.GetByText("Ihr Konto ist aktiv.", new PageGetByTextOptions { Exact = false })).ToBeVisibleAsync();
        await admin.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Zur Anmeldung" }).First.ClickAsync();
    }

    private static async Task<IReadOnlyList<string>> EnrolAnAuthenticatorAsync(WebPage admin, string signInName)
    {
        await admin.SignInAsync(signInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await Expect(admin.Heading("Anmeldung in zwei Schritten einrichten")).ToBeVisibleAsync();
        await admin.ScreenshotEveryLookAsync("enrol");
        await admin.Button("Einrichten").ClickAsync();
        await Expect(admin.Page.GetByRole(AriaRole.Img, new PageGetByRoleOptions { Name = "QR-Code für Ihre Authenticator-App" })).ToBeVisibleAsync();
        var shown = await admin.Page.Locator("code").InnerTextAsync();
        var key = string.Concat(shown.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        await admin.ScreenshotEveryLookAsync("enrol-authenticator");
        await admin.Field("Code aus der App").FillAsync(Totp.Code(key, Totp.StepAt(DateTimeOffset.UtcNow)));
        await admin.Button("Einschalten").ClickAsync();

        var list = admin.Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Wiederherstellungscodes" });
        await Expect(list).ToBeVisibleAsync();
        var recoveryCodes = await list.Locator("li").AllInnerTextsAsync();
        recoveryCodes.Count.ShouldBe(10);
        await admin.ScreenshotEveryLookAsync("recovery-codes");
        await admin.Page.GetByLabel("Ich habe die Codes aufbewahrt").CheckAsync();
        await admin.Button("Weiter").ClickAsync();
        await Expect(admin.Heading($"Willkommen, {AdminName}")).ToBeVisibleAsync();
        await admin.ShouldBeCleanAsync();
        return recoveryCodes;
    }

    private async Task<People.IssuedAccount> InviteTheAdminOfANewCompanyAsync(string companyName, string code)
    {
        await using var platform = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Desktop);
        await SignInAsTheOperatorAsync(platform);
        await platform.Button("Neue Firma").ClickAsync();
        var creation = platform.Dialog("Neue Firma");
        await creation.GetByLabel(WebPage.Label("Name")).FillAsync(companyName);
        await creation.GetByLabel(WebPage.Label("Kürzel")).FillAsync(code);
        await platform.ScreenshotAsync("company-new", fullPage: false);
        await creation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Erstellen", Exact = true }).ClickAsync();
        await Expect(creation).ToBeHiddenAsync();

        await platform.Button($"Admin einladen: {companyName}").ClickAsync();
        var invitation = platform.Dialog($"Admin von {companyName} einladen");
        await invitation.GetByLabel(WebPage.Label("Anmeldename vor dem @")).FillAsync("chef");
        await invitation.GetByLabel(WebPage.Label("Vollständiger Name")).FillAsync(AdminName);
        await invitation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Einladung erstellen" }).ClickAsync();

        var details = platform.Dialog("Diese Angaben weitergeben");
        await Expect(details).ToBeVisibleAsync();
        var issued = new People.IssuedAccount(
            await details.Locator("dd").Nth(0).InnerTextAsync(),
            await details.Locator("dd").Nth(1).InnerTextAsync());
        await platform.ScreenshotAsync("company-invitation", fullPage: false);
        await details.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Fertig" }).ClickAsync();
        await Expect(details).ToBeHiddenAsync();
        await platform.ScreenshotEveryLookAsync("companies", fullPage: false);
        await platform.ShouldBeCleanAsync();
        return issued;
    }

    private async Task SignInAsTheOperatorAsync(WebPage platform)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var operatorAccount = await fixture.OperatorAsync(cancellationToken);
        await platform.Page.GotoAsync("/sign-in");
        await platform.SignInAsync(AppHostFixture.OperatorSignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await platform.Field("Code").FillAsync(await operatorAccount.UnusedCodeAsync(cancellationToken));
        await platform.Button("Bestätigen").ClickAsync();
        await Expect(platform.Heading("Firmen")).ToBeVisibleAsync();
    }
}
