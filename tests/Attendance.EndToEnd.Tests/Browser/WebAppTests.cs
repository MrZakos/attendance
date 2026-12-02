using System.Net;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class WebAppTests(AppHostFixture fixture, BrowserFixture browser)
{
    private const string NoncePlaceholder = "CSP_NONCE";

    [Fact]
    public async Task TheAppLoadsUnderItsPolicyWithoutAViolation()
    {
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Desktop);

        var response = await web.Page.GotoAsync("/");

        response.ShouldNotBeNull();
        response.Status.ShouldBe(200);
        var headers = await response.AllHeadersAsync();
        headers["content-security-policy"].ShouldStartWith("default-src 'self'; style-src 'self' 'nonce-");
        headers["x-content-type-options"].ShouldBe("nosniff");
        await Expect(web.Heading("Anmelden")).ToBeVisibleAsync();
        new Uri(web.Page.Url).AbsolutePath.ShouldBe("/sign-in");
        (await web.Page.Locator("style[data-emotion]").CountAsync()).ShouldBeGreaterThan(0);
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task ADeepLinkOpensItsPageWithTheTimeNowCredit()
    {
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);

        var response = await web.Page.GotoAsync("/about");

        response.ShouldNotBeNull();
        response.Status.ShouldBe(200);
        await Expect(web.Heading("Über Attendance")).ToBeVisibleAsync();
        await Expect(web.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "World Time API by Time.Now" }))
            .ToHaveAttributeAsync("href", "https://time.now");
        await web.ShouldBeCleanAsync();
    }

    [Theory]
    [InlineData("/api/v1/nothing-here")]
    [InlineData("/auth/nothing-here")]
    [InlineData("/assets/nothing-here.js")]
    [InlineData("/assets/nothing-here")]
    public async Task PathsOutsideTheAppNeverAnswerWithThePage(string path)
    {
        using var client = fixture.NewBrowser();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).ShouldBeOneOf(401, 404);
        string.Equals(response.Content.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
    }

    [Theory]
    [InlineData("//index.html")]
    [InlineData("///index.html")]
    public async Task ThePageTemplateIsNeverServedWithoutItsPolicy(string path)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = new HttpClient();

        using var response = await client.GetAsync(new Uri($"{fixture.GatewayAddress.GetLeftPart(UriPartial.Authority)}{path}"), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        body.ShouldNotContain(NoncePlaceholder);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            response.Headers.Contains("Content-Security-Policy").ShouldBeTrue();
        }
    }

    [Theory]
    [InlineData("de-CH", "Anmelden")]
    [InlineData("en-GB", "Sign in")]
    [InlineData("fr-CH", "Anmelden")]
    public async Task TheFirstLanguageFollowsTheBrowserAndFallsBackToGerman(string locale, string heading)
    {
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, locale, WebPage.Phone);

        await web.Page.GotoAsync("/sign-in");

        await Expect(web.Heading(heading)).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task TheLanguageSwitchChangesTheTextsAndIsRemembered()
    {
        await using var web = await WebPage.OpenAsync(browser, fixture.GatewayAddress, "de-CH", WebPage.Phone);
        await web.Page.GotoAsync("/sign-in");
        await Expect(web.Heading("Anmelden")).ToBeVisibleAsync();

        await web.Button("Sprache DE (Deutsch). Andere Sprache wählen").ClickAsync();
        await web.Page.GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "English" }).ClickAsync();

        await Expect(web.Heading("Sign in")).ToBeVisibleAsync();
        await Expect(web.Page.Locator("html")).ToHaveAttributeAsync("lang", "en");
        await web.Page.ReloadAsync();
        await Expect(web.Heading("Sign in")).ToBeVisibleAsync();
        await web.ShouldBeCleanAsync();
    }

    [Fact]
    public async Task TheManifestAndItsIconsAreServedSoTheAppCanBeInstalled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = fixture.NewBrowser();

        using var manifest = await client.GetAsync("/manifest.webmanifest", cancellationToken);

        manifest.StatusCode.ShouldBe(HttpStatusCode.OK);
        manifest.Content.Headers.ContentType?.MediaType.ShouldBe("application/manifest+json");
        var body = JsonElement.Parse(await manifest.Content.ReadAsStringAsync(cancellationToken));
        body.GetProperty("name").GetString().ShouldBe("Attendance");
        foreach (var icon in body.GetProperty("icons").EnumerateArray())
        {
            using var image = await client.GetAsync(icon.GetProperty("src").GetString()!, cancellationToken);
            image.StatusCode.ShouldBe(HttpStatusCode.OK);
            image.Content.Headers.ContentType?.MediaType.ShouldBe(icon.GetProperty("type").GetString());
        }
    }
}
