using System.Net;
using Attendance.Api.WebApp;

namespace Attendance.Api.Tests;

public sealed class WebAppHostingTests(WebAppHost host) : IClassFixture<WebAppHost>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    [InlineData("/index.html")]
    public async Task ThePageAlwaysCarriesItsPolicyAndAFreshNonce(string path)
    {
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Address(path), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem().ShouldContain("'nonce-");
        body.ShouldNotContain(WebAppShell.NoncePlaceholder);
    }

    [Theory]
    [InlineData("//index.html")]
    [InlineData("///index.html")]
    [InlineData("/INDEX.HTML")]
    [InlineData("/index.htm")]
    public async Task NoOtherSpellingServesTheTemplateWithoutThePolicy(string path)
    {
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Address(path), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        body.ShouldNotContain(WebAppShell.NoncePlaceholder);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            response.Headers.Contains("Content-Security-Policy").ShouldBeTrue();
        }
    }

    [Fact]
    public async Task AssetsAreServedForAYear()
    {
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Address("/assets/app.js"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl!.ToString().ShouldBe(WebAppFiles.ImmutableAsset);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(WebAppHost.Script);
    }

    [Theory]
    [InlineData("/assets/missing.js")]
    [InlineData("/assets/missing")]
    [InlineData("/ASSETS/missing")]
    public async Task AMissingAssetIsNotFoundAndNeverThePage(string path)
    {
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, Address(path));
        request.Headers.Add("Cookie", "attendance=not-a-session");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.Contains("Content-Security-Policy").ShouldBeFalse();
    }

    [Fact]
    public async Task OtherFilesAreServedButNeverCachedForLong()
    {
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Address("/manifest.webmanifest"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/manifest+json");
        response.Headers.CacheControl!.ToString().ShouldBe("no-cache");
    }

    [Fact]
    public void StaticFilesKnowNoPageType()
    {
        WebAppFiles.StaticContentTypes.TryGetContentType("index.html", out _).ShouldBeFalse();
        WebAppFiles.StaticContentTypes.TryGetContentType("INDEX.HTM", out _).ShouldBeFalse();
        WebAppFiles.StaticContentTypes.TryGetContentType("app.js", out _).ShouldBeTrue();
    }

    private static Uri Address(string path) => new($"http://localhost{path}");
}
