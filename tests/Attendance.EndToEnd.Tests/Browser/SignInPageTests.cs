using Attendance.Infrastructure.Demo;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class SignInPageTests(AppHostFixture fixture, BrowserFixture browser)
{
    private const string CompanyName = "Muster AG";
    private const string EmployeeName = "Anna Muster";

    public static TheoryData<string, string> Looks => new()
    {
        { "de-CH", WebPage.Phone },
        { "de-CH", WebPage.Desktop },
        { "en", WebPage.Phone },
        { "en", WebPage.Desktop },
    };

    [Fact]
    public async Task AnEmployeeSignsInLandsOnTheClockInTheCompanysZoneAndSignsOut()
    {
        var employee = await EmployeeAsync();
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Desktop);
        await web.Page.GotoAsync("/");
        await Expect(web.Heading("Anmelden")).ToBeVisibleAsync();

        await web.SignInAsync(employee, People.Password, "Anmeldename", "Passwort", "Anmelden");

        await Expect(web.Heading("Stempeln")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("Zeiten in Europe/Zurich, von einem Zeitdienst, nie von Ihrem Gerät.")).ToBeVisibleAsync();
        await Expect(web.Page.GetByRole(AriaRole.Banner).GetByText(CompanyName)).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();

        await web.Button($"Konto von {EmployeeName}").ClickAsync();
        await web.Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Abmelden" }).ClickAsync();

        await Expect(web.Heading("Anmelden")).ToBeVisibleAsync();
        await web.Page.GotoAsync("/");
        await Expect(web.Heading("Anmelden")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task AWrongPasswordIsExplainedAndNobodyIsSignedIn()
    {
        var employee = await EmployeeAsync();
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "en", WebPage.Phone);
        await web.Page.GotoAsync("/sign-in");

        await web.SignInAsync(employee, "Not-The-Password-1", "Sign-in name", "Password", "Sign in");

        await Expect(web.Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync(
            "The sign-in name or password is not correct. After several failed attempts, sign-in is blocked for a few minutes.");
        await Expect(web.Heading("Sign in")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task OneTapOnADemoAccountSignsInAsThatAccount()
    {
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);
        await web.Page.GotoAsync("/sign-in");
        await Expect(web.Heading("Demo-Konten")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();

        await web.Button("Anmelden als Mitarbeitende").ClickAsync();

        await Expect(web.Heading("Stempeln")).ToBeVisibleAsync();
        await Expect(web.Page.GetByRole(AriaRole.Banner).GetByText(DemoCredentials.CompanyName)).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public async Task TheScreensLookRightInEachLanguageAndSize(string locale, string device)
    {
        var german = string.Equals(locale, "de-CH", StringComparison.Ordinal);
        var employee = await EmployeeAsync();
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, locale, device);

        await web.Page.GotoAsync("/sign-in");
        await Expect(web.Heading(german ? "Anmelden" : "Sign in")).ToBeVisibleAsync();
        await Expect(web.Heading(german ? "Demo-Konten" : "Demo accounts")).ToBeVisibleAsync();
        await web.ScreenshotAsync("sign-in");

        await web.SignInAsync(
            employee,
            People.Password,
            german ? "Anmeldename" : "Sign-in name",
            german ? "Passwort" : "Password",
            german ? "Anmelden" : "Sign in");
        await Expect(web.Heading(german ? "Stempeln" : "Clock")).ToBeVisibleAsync();
        await web.ScreenshotAsync("clock");

        await web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = german ? "Über die App" : "About" }).ClickAsync();
        await Expect(web.Heading(german ? "Über Attendance" : "About Attendance")).ToBeVisibleAsync();
        await web.ScreenshotAsync("about");
        await web.ShouldBeCleanAsync();
    }

    private async Task<string> EmployeeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, CompanyName, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "anna", EmployeeName, cancellationToken);
        using var activation = fixture.NewBrowser();
        await activation.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        return hired.SignInName;
    }
}
