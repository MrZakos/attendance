using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class PasskeyFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    [Fact]
    public async Task APasskeyServesAsTheSecondStep()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (company, _) = await People.NewCompanyAsync(platform, cancellationToken);
        var admin = await People.AddAdminAsync(platform, company, "keys", cancellationToken);
        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync(admin.SignInName, admin.Code, People.Password, cancellationToken);
        }

        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "en", WebPage.Desktop);
        await web.UseVirtualAuthenticatorAsync();
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(admin.SignInName, People.Password, "Sign-in name", "Password", "Sign in");
        await Expect(web.Heading("Set up two-step sign-in")).ToBeVisibleAsync();
        await web.Button("Create passkey").ClickAsync();
        await Expect(web.Heading("Welcome, Company Admin")).ToBeVisibleAsync();

        await web.Button("Account of Company Admin").ClickAsync();
        await web.Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Sign out" }).ClickAsync();
        await web.SignInAsync(admin.SignInName, People.Password, "Sign-in name", "Password", "Sign in");
        await Expect(web.Heading("Confirm with your passkey")).ToBeVisibleAsync();
        await web.Button("Use passkey").ClickAsync();

        await Expect(web.Heading("Welcome, Company Admin")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task RemovingAPasskeyAsksToConfirmWithASecondStepFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "keyholder", "Key Holder", cancellationToken);
        using (var activation = fixture.NewBrowser())
        {
            await activation.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        }

        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "en", WebPage.Desktop);
        await web.UseVirtualAuthenticatorAsync();
        await web.Page.GotoAsync("/sign-in");
        await web.SignInAsync(hired.SignInName, People.Password, "Sign-in name", "Password", "Sign in");
        await Expect(web.Heading("Welcome, Key Holder")).ToBeVisibleAsync();
        await web.Page.GotoAsync("/account");
        await web.Button("Add passkey").ClickAsync();
        await Expect(web.Page.GetByText("Passkey 1", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();

        await web.Button("Account of Key Holder").ClickAsync();
        await web.Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Sign out" }).ClickAsync();
        await web.SignInAsync(hired.SignInName, People.Password, "Sign-in name", "Password", "Sign in");
        await Expect(web.Heading("Welcome, Key Holder")).ToBeVisibleAsync();
        await web.Page.GotoAsync("/account");
        await web.Button("Remove Passkey 1").ClickAsync();
        await web.Dialog("Remove the passkey Passkey 1?").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();

        var confirmation = web.Dialog("Confirm it's you");
        await Expect(confirmation).ToBeVisibleAsync();
        await web.ScreenshotAsync("reauthenticate");
        await confirmation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Sign in with a passkey instead" }).ClickAsync();
        await confirmation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Use passkey" }).ClickAsync();

        await Expect(confirmation).ToBeHiddenAsync();
        await Expect(web.Page.GetByText("No passkeys yet.")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }
}
