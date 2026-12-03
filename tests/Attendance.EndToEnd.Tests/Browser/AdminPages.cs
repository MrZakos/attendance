using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

internal static class AdminPages
{
    public static async Task<WebPage> SignInAsync(
        AppHostFixture fixture,
        BrowserFixture browser,
        People.Company company,
        string device,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(company);

        var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", device);
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(company.AdminSignInName, People.Password, "Anmeldename", "Passwort", "Anmelden");
        await web.Field("Code").FillAsync(await company.Admin.UnusedCodeAsync(cancellationToken));
        await web.Button("Bestätigen").ClickAsync();
        await Expect(web.Heading("Personal")).ToBeVisibleAsync();
        return web;
    }

    public static Task OpenTabAsync(WebPage web, string name)
    {
        ArgumentNullException.ThrowIfNull(web);

        return web.Page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = name, Exact = true }).ClickAsync();
    }

    public static ILocator Notice(WebPage web)
    {
        ArgumentNullException.ThrowIfNull(web);

        return web.Page.Locator("output");
    }
}
