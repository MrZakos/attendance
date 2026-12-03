using System.Net;
using System.Text.Json;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;

namespace Attendance.Gateway.Tests;

public sealed class GatewayTests
{
    private const string First = "127.0.0.2";
    private const string Second = "127.0.0.3";
    private static readonly TimeSpan NoRefill = TimeSpan.FromHours(1);

    [Fact]
    public async Task AClientsOwnForwardedHeadersAreReplaced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);

        var seen = await ForwardedAsync(client, "203.0.113.9", "https", cancellationToken);

        seen.GetProperty("path").GetString().ShouldBe("/api/v1/me/status");
        seen.GetProperty("forwardedFor").GetString().ShouldBe(First);
        seen.GetProperty("forwardedProto").GetString().ShouldBe("http");
    }

    [Fact]
    public async Task OnlyTheTrustedIngressPassesAClientAddressOn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken, trustedNetwork: $"{First}/32");
        using var ingress = gateway.ClientFrom(First);
        using var stranger = gateway.ClientFrom(Second);

        var throughIngress = await ForwardedAsync(ingress, "203.0.113.9", "https", cancellationToken);
        var direct = await ForwardedAsync(stranger, "203.0.113.9", "https", cancellationToken);

        throughIngress.GetProperty("forwardedFor").GetString().ShouldBe("203.0.113.9");
        throughIngress.GetProperty("forwardedProto").GetString().ShouldBe("https");
        direct.GetProperty("forwardedFor").GetString().ShouldBe(Second);
        direct.GetProperty("forwardedProto").GetString().ShouldBe("http");
    }

    [Fact]
    public async Task EachClientAddressHasItsOwnAllowance()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 3, TokensPerPeriod = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var first = gateway.ClientFrom(First);
        using var second = gateway.ClientFrom(Second);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var allowed = await first.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
            allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var refused = await first.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        using var other = await second.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta!.Value.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(1));
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        problem.GetProperty("code").GetString().ShouldBe(RateLimitAnswers.Code);
        problem.GetProperty("status").GetInt32().ShouldBe(429);
        problem.TryGetProperty("traceId", out _).ShouldBeTrue();
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TooManyRequestsInFlightAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { ConcurrentRequests = 2 }, cancellationToken);
        using var first = gateway.ClientFrom(First);
        using var second = gateway.ClientFrom(Second);
        var held = await HoldAsync(gateway, first, 2, cancellationToken);

        using var refused = await second.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        await ReleaseAsync(gateway, held);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task OneAddressCannotHoldEverySlot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { ConcurrentRequests = 10, ConcurrentRequestsPerAddress = 2 }, cancellationToken);
        using var first = gateway.ClientFrom(First);
        using var second = gateway.ClientFrom(Second);
        var held = await HoldAsync(gateway, first, 2, cancellationToken);

        using var refused = await first.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        using var other = await second.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        await ReleaseAsync(gateway, held);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SlowRequestsAreCutOff()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { RequestTimeout = TimeSpan.FromSeconds(1) }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var timedOut = await client.GetAsync(new Uri("/slow/forever", UriKind.Relative), cancellationToken);

        timedOut.StatusCode.ShouldBe(HttpStatusCode.GatewayTimeout);
        (await timedOut.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("code").GetString().ShouldBe(GatewayRegistration.TimeoutCode);
    }

    [Fact]
    public async Task EveryRoutesProxyWaitsLongerThanItsTimeLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var limits = new GatewayLimits { RequestTimeout = TimeSpan.FromSeconds(1), ImportRequestTimeout = TimeSpan.FromSeconds(10) };
        await using var gateway = await GatewayHost.StartAsync(limits, cancellationToken);

        var config = gateway.Services.GetRequiredService<IProxyConfigProvider>().GetConfig();
        var policies = gateway.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value.Policies;
        var clusters = config.Clusters.ToDictionary(cluster => cluster.ClusterId, StringComparer.Ordinal);

        config.Routes.Count.ShouldBe(2);
        foreach (var route in config.Routes)
        {
            var limit = policies[route.TimeoutPolicy!].Timeout!.Value;
            var activity = clusters[route.ClusterId!].HttpRequest!.ActivityTimeout!.Value;
            (activity - limit).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(1), route.RouteId);
        }
    }

    [Fact]
    public async Task TheImportRouteHasItsOwnLongerTimeLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var limits = new GatewayLimits { RequestTimeout = TimeSpan.FromSeconds(1), ImportRequestTimeout = TimeSpan.FromSeconds(10) };
        await using var gateway = await GatewayHost.StartAsync(limits, cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var file = new StringContent("personnelNumber,displayName,localName", System.Text.Encoding.UTF8, "text/csv");

        using var imported = await client.PostAsync(new Uri("/api/v1/employees/import", UriKind.Relative), file, cancellationToken);

        StubApi.ImportDelay.ShouldBeGreaterThan(limits.RequestTimeout);
        imported.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheImportRouteIsCutOffAtItsOwnLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var limits = new GatewayLimits { RequestTimeout = TimeSpan.FromSeconds(1), ImportRequestTimeout = TimeSpan.FromSeconds(1.5) };
        await using var gateway = await GatewayHost.StartAsync(limits, cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var file = new StringContent("personnelNumber,displayName,localName", System.Text.Encoding.UTF8, "text/csv");

        using var timedOut = await client.PostAsync(new Uri("/api/v1/employees/import", UriKind.Relative), file, cancellationToken);

        StubApi.ImportDelay.ShouldBeGreaterThan(limits.ImportRequestTimeout);
        timedOut.StatusCode.ShouldBe(HttpStatusCode.GatewayTimeout);
        (await timedOut.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("code").GetString().ShouldBe(GatewayRegistration.TimeoutCode);
    }

    [Fact]
    public async Task BodiesOverTheLimitAreRefusedBeforeTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { MaxRequestBodyBytes = 1024 }, cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var body = new ByteArrayContent(new byte[2048]);

        using var refused = await client.PostAsync(new Uri("/api/v1/employees/import", UriKind.Relative), body, cancellationToken);

        await RefusedAsync(gateway, refused, HttpStatusCode.RequestEntityTooLarge, GatewayRegistration.BodyTooLargeCode, cancellationToken);
    }

    [Fact]
    public async Task ChunkedBodiesWithinTheLimitAreForwarded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { MaxRequestBodyBytes = 1024 }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var forwarded = await client.SendAsync(Chunked(512), cancellationToken);

        forwarded.StatusCode.ShouldBe(HttpStatusCode.OK);
        gateway.Api.Paths.ShouldBe(["/api/v1/employees"]);
    }

    [Fact]
    public async Task ChunkedBodiesOverTheLimitAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { MaxRequestBodyBytes = 1024 }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var refused = await client.SendAsync(Chunked(64 * 1024), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("code").GetString().ShouldBe(GatewayRegistration.BodyTooLargeCode);
    }

    [Fact]
    public async Task SignInBodiesOverTheApisLimitAreRefusedBeforeTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var body = new ByteArrayContent(new byte[SignInRequests.LargestBody + 1]);

        using var refused = await client.PostAsync(new Uri("/auth/sign-in/passkey", UriKind.Relative), body, cancellationToken);

        await RefusedAsync(gateway, refused, HttpStatusCode.RequestEntityTooLarge, GatewayRegistration.BodyTooLargeCode, cancellationToken);
    }

    [Fact]
    public async Task ChunkedSignInBodiesOverTheApisLimitAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var refused = await client.SendAsync(Chunked((int)SignInRequests.LargestBody * 2, "/AUTH/sign-in/passkey"), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await refused.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("code").GetString().ShouldBe(GatewayRegistration.BodyTooLargeCode);
    }

    [Fact]
    public async Task SignInBodiesWithinTheApisLimitAndLargerBodiesElsewhereAreForwarded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var signIn = await client.SendAsync(Chunked((int)SignInRequests.LargestBody, "/auth/sign-in"), cancellationToken);
        using var elsewhere = await client.SendAsync(Chunked((int)SignInRequests.LargestBody * 2, "/api/v1/employees"), cancellationToken);
        using var lookalike = await client.SendAsync(Chunked((int)SignInRequests.LargestBody * 2, "/authority"), cancellationToken);

        gateway.Api.Paths.ShouldBe(["/auth/sign-in", "/api/v1/employees", "/authority"]);
    }

    [Fact]
    public async Task GrpcIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var body = new ByteArrayContent(new byte[10]);
        body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/grpc");

        using var refused = await client.PostAsync(new Uri("/api/v1/employees", UriKind.Relative), body, cancellationToken);

        await RefusedAsync(gateway, refused, HttpStatusCode.UnsupportedMediaType, GatewayRegistration.UnsupportedMediaTypeCode, cancellationToken);
    }

    [Fact]
    public async Task HealthIsTheGatewaysOwnAndNeverLimited()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        foreach (var path in new[] { "/health", "/alive", "/health", "/alive" })
        {
            using var health = await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
            health.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await health.Content.ReadAsStringAsync(cancellationToken)).ShouldBe("Healthy");
        }

        gateway.Api.Paths.ShouldBeEmpty();
    }

    [Fact]
    public async Task OtherPathsUnderHealthAreForwardedAndLimited()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        using var forwarded = await client.GetAsync(new Uri("/health/x", UriKind.Relative), cancellationToken);
        using var limited = await client.GetAsync(new Uri("/health/x", UriKind.Relative), cancellationToken);

        forwarded.StatusCode.ShouldBe(HttpStatusCode.OK);
        gateway.Api.Paths.ShouldBe(["/health/x"]);
        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static HttpRequestMessage Chunked(int bytes, string path = "/api/v1/employees")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StreamContent(new MemoryStream(new byte[bytes])) };
        request.Headers.TransferEncodingChunked = true;
        return request;
    }

    private static async Task<JsonElement> ForwardedAsync(HttpClient client, string claimedFor, string claimedProto, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/status");
        request.Headers.Add("X-Forwarded-For", claimedFor);
        request.Headers.Add("X-Forwarded-Proto", claimedProto);
        using var response = await client.SendAsync(request, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    private static async Task<Task<HttpResponseMessage>[]> HoldAsync(GatewayHost gateway, HttpClient client, int count, CancellationToken cancellationToken)
    {
        var held = Enumerable.Range(0, count)
            .Select(index => client.GetAsync(new Uri($"/slow/{index}", UriKind.Relative), cancellationToken))
            .ToArray();
        while (gateway.Api.Paths.Count < count)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }

        return held;
    }

    private static async Task ReleaseAsync(GatewayHost gateway, Task<HttpResponseMessage>[] held)
    {
        gateway.Api.Gate.SetResult();
        foreach (var response in await Task.WhenAll(held))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Dispose();
        }
    }

    private static async Task RefusedAsync(GatewayHost gateway, HttpResponseMessage refused, HttpStatusCode status, string code, CancellationToken cancellationToken)
    {
        refused.StatusCode.ShouldBe(status);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        problem.GetProperty("code").GetString().ShouldBe(code);
        gateway.Api.Paths.ShouldBeEmpty();
    }
}
