using System.Net;

namespace Attendance.Gateway.Tests;

public sealed class SecurityHeaderTests
{
    private const string Client = "127.0.0.2";
    private const string Loopback = "127.0.0.0/8";
    private static readonly TimeSpan NoRefill = TimeSpan.FromHours(1);

    [Fact]
    public async Task EveryAnswerTellsBrowsersNotToGuessItsType()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokensPerPeriod = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var client = gateway.ClientFrom(Client);

        using var proxied = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        using var refused = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);

        proxied.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        foreach (var answer in new[] { proxied, refused })
        {
            answer.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        }
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Development", false)]
    public async Task HttpsAnswersCarryStrictTransportSecurityOutsideDevelopment(string environment, bool expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits(), cancellationToken, Loopback, environment);
        using var client = gateway.ClientFrom(Client);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/auth/session", UriKind.Relative));
        request.Headers.Host = "attendance.example";
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var answer = await client.SendAsync(request, cancellationToken);

        answer.StatusCode.ShouldBe(HttpStatusCode.OK);
        answer.Headers.TryGetValues("Strict-Transport-Security", out var values).ShouldBe(expected);
        if (expected)
        {
            values!.ShouldBe(["max-age=31536000"]);
        }
    }

    [Fact]
    public async Task AssetsDoNotSpendTheAddressAllowance()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokensPerPeriod = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var client = gateway.ClientFrom(Client);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var asset = await client.GetAsync(new Uri($"{GatewayRegistration.AssetsPath}/app-{attempt}.js", UriKind.Relative), cancellationToken);
            asset.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var allowed = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);
        using var refused = await client.GetAsync(new Uri("/auth/session", UriKind.Relative), cancellationToken);

        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task OnlyReadingAssetsIsLeftOutOfTheAllowance()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { TokensPerAddress = 1, TokensPerPeriod = 1, TokenPeriod = NoRefill }, cancellationToken);
        using var client = gateway.ClientFrom(Client);

        using var first = await client.PostAsync(new Uri($"{GatewayRegistration.AssetsPath}/app.js", UriKind.Relative), new StringContent("{}"), cancellationToken);
        using var second = await client.PostAsync(new Uri($"{GatewayRegistration.AssetsPath}/app.js", UriKind.Relative), new StringContent("{}"), cancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AssetsStillCountAgainstTheRequestsInFlightPerAddress()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var gateway = await GatewayHost.StartAsync(new GatewayLimits { ConcurrentRequests = 10, ConcurrentRequestsPerAddress = 2 }, cancellationToken);
        using var client = gateway.ClientFrom(Client);
        var held = Enumerable.Range(0, 2)
            .Select(index => client.GetAsync(new Uri($"{GatewayRegistration.AssetsPath}/slow/{index}.js", UriKind.Relative), cancellationToken))
            .ToArray();
        while (gateway.Api.Paths.Count < held.Length)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        }

        using var refused = await client.GetAsync(new Uri($"{GatewayRegistration.AssetsPath}/app.js", UriKind.Relative), cancellationToken);
        gateway.Api.Gate.SetResult();
        foreach (var response in await Task.WhenAll(held))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            response.Dispose();
        }

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}
