using System.Net;
using System.Text.Json;
using Attendance.ServiceDefaults;

namespace Attendance.Gateway.Tests;

public sealed class GatewayTests
{
    private const string First = "127.0.0.2";
    private const string Second = "127.0.0.3";

    [Fact]
    public async Task RequestsReachTheApiWithTheClientAddress()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me/status");
        request.Headers.Add("X-Forwarded-For", "203.0.113.9");

        using var response = await client.SendAsync(request, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var seen = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        seen.GetProperty("path").GetString().ShouldBe("/api/v1/me/status");
        seen.GetProperty("forwardedFor").GetString().ShouldBe(First);
        seen.GetProperty("forwardedProto").GetString().ShouldBe("http");
    }

    [Fact]
    public async Task EachClientAddressHasItsOwnAllowance()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 3, TokensPerSecond = 1 }, cancellationToken);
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
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TooManyRequestsInFlightAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { ConcurrentRequests = 2 }, cancellationToken);
        using var client = gateway.ClientFrom(First);
        var held = new[]
        {
            client.GetAsync(new Uri("/slow/1", UriKind.Relative), cancellationToken),
            client.GetAsync(new Uri("/slow/2", UriKind.Relative), cancellationToken),
        };
        while (gateway.Api.Paths.Count < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }

        using var refused = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        gateway.Api.Gate.SetResult();
        var finished = await Task.WhenAll(held);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        foreach (var response in finished)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Dispose();
        }
    }

    [Fact]
    public async Task BodiesOverTheLimitAreRefusedBeforeTheApi()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { MaxRequestBodyBytes = 1024 }, cancellationToken);
        using var client = gateway.ClientFrom(First);
        using var body = new ByteArrayContent(new byte[2048]);

        using var refused = await client.PostAsync(new Uri("/api/v1/employees/import", UriKind.Relative), body, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        problem.GetProperty("code").GetString().ShouldBe(GatewayRegistration.BodyTooLargeCode);
        gateway.Api.Paths.ShouldBeEmpty();
    }

    [Fact]
    public async Task HealthIsTheGatewaysOwnAndNeverLimited()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokensPerSecond = 1 }, cancellationToken);
        using var client = gateway.ClientFrom(First);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var health = await client.GetAsync(new Uri("/health", UriKind.Relative), cancellationToken);
            health.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await health.Content.ReadAsStringAsync(cancellationToken)).ShouldBe("Healthy");
        }

        gateway.Api.Paths.ShouldBeEmpty();
    }
}
