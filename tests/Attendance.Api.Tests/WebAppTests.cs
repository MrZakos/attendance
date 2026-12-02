using System.Text.RegularExpressions;
using Attendance.Api.WebApp;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Api.Tests;

public sealed partial class WebAppTests(ApiHost host) : IClassFixture<ApiHost>, IDisposable
{
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("attendance-web");

    [Theory]
    [InlineData("", true)]
    [InlineData("clock", true)]
    [InlineData("admin/employees", true)]
    [InlineData("apiary", true)]
    [InlineData("api/v1/unknown", false)]
    [InlineData("API/v1/me/status", false)]
    [InlineData("/auth/session", false)]
    [InlineData("openapi/v1.json", false)]
    [InlineData("scalar", false)]
    [InlineData("health", false)]
    [InlineData("alive", false)]
    public void OnlyPathsOutsideTheApiReachTheApp(string path, bool reachesTheApp) =>
        ClientRoute.IsClientPath(path).ShouldBe(reachesTheApp);

    [Fact]
    public void EveryRouteOfTheApiStartsWithAReservedPrefix()
    {
        var patterns = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(endpoint => endpoint.RoutePattern.RawText ?? string.Empty)
            .Where(pattern => !pattern.Contains($":{ClientRoute.Name}}}", StringComparison.Ordinal)
                && !string.Equals(pattern, $"/{WebAppShell.IndexFile}", StringComparison.Ordinal))
            .ToList();

        patterns.ShouldNotBeEmpty();
        patterns.ShouldAllBe(pattern => !ClientRoute.IsClientPath(pattern));
    }

    [Fact]
    public async Task EachPageGetsAFreshNonceInItsPolicyAndItsTags()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_webRoot.FullName, WebAppShell.IndexFile),
            $"<meta property=\"csp-nonce\" nonce=\"{WebAppShell.NoncePlaceholder}\"><script type=\"module\" nonce=\"{WebAppShell.NoncePlaceholder}\" src=\"/assets/app.js\"></script>",
            TestContext.Current.CancellationToken);
        var shell = new WebAppShell(new FakeWebHostEnvironment(_webRoot.FullName, "Production"));

        var first = await ServeAsync(shell);
        var second = await ServeAsync(shell);

        string.Equals(first.Nonce, second.Nonce, StringComparison.Ordinal).ShouldBeFalse();
        foreach (var page in new[] { first, second })
        {
            page.Policy.ShouldBe(WebAppShell.Policy(page.Nonce));
            page.CacheControl.ShouldBe("no-cache");
            page.Body.ShouldNotContain(WebAppShell.NoncePlaceholder);
            NonceAttribute().Matches(page.Body).Select(match => match.Groups["nonce"].Value).ShouldBe([page.Nonce, page.Nonce]);
        }
    }

    [Fact]
    public async Task AMissingBuildAnswersThatTheAppIsNotBuilt()
    {
        var shell = new WebAppShell(new FakeWebHostEnvironment(_webRoot.FullName, "Production"));

        var result = await shell.ServeAsync(new DefaultHttpContext());

        var problem = result.ShouldBeOfType<ProblemHttpResult>();
        problem.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        problem.ProblemDetails.Extensions[Problems.CodeExtension].ShouldBe(WebAppShell.NotBuiltCode);
    }

    public void Dispose() => _webRoot.Delete(recursive: true);

    private static async Task<(string Nonce, string Policy, string CacheControl, string Body)> ServeAsync(WebAppShell shell)
    {
        var context = new DefaultHttpContext();
        var result = (await shell.ServeAsync(context)).ShouldBeOfType<ContentHttpResult>();
        var policy = context.Response.Headers.ContentSecurityPolicy.ToString();
        var nonce = PolicyNonce().Match(policy).Groups["nonce"].Value;
        result.ContentType.ShouldBe("text/html; charset=utf-8");
        return (nonce, policy, context.Response.Headers.CacheControl.ToString(), result.ResponseContent ?? string.Empty);
    }

    [GeneratedRegex("nonce=\"(?<nonce>[^\"]+)\"", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NonceAttribute();

    [GeneratedRegex("'nonce-(?<nonce>[^']+)'", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PolicyNonce();
}
