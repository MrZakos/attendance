using System.Net;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Attendance.Gateway.Tests;

public sealed class TrustedForwardingTests
{
    private const string Section = "Gateway";
    private const string Client = "203.0.113.9";
    private const string Spoofed = "198.51.100.7";
    private const string Ingress = "100.100.0.5";
    private const string GatewayCopy = "10.1.2.3";
    private static readonly string[] PrivateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10"];

    [Fact]
    public void InDevelopmentOnlyLoopbackIsTrusted()
    {
        var options = Options([], development: true);

        options.ForwardedHeaders.ShouldBe(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
        options.ForwardLimit.ShouldBe(1);
        options.KnownProxies.ShouldBeEmpty();
        options.KnownIPNetworks.ShouldContain(network => network.Contains(IPAddress.Loopback));
        options.KnownIPNetworks.ShouldNotContain(network => network.Contains(IPAddress.Parse("203.0.113.9")));
    }

    [Fact]
    public void ConfiguredNetworksAreTheOnlyOnesTrusted()
    {
        var options = Options(["10.20.0.0/16"], development: true);

        options.KnownIPNetworks.ShouldContain(network => network.Contains(IPAddress.Parse("10.20.3.4")));
        options.KnownIPNetworks.ShouldNotContain(network => network.Contains(IPAddress.Loopback));
    }

    [Fact]
    public void OutsideDevelopmentTheNetworksMustBeNamed() =>
        Should.Throw<InvalidOperationException>(() => Options([], development: false));

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    public void AForwardLimitOutsideOneOrTwoIsRefused(string limit) =>
        Should.Throw<InvalidOperationException>(() => Options(PrivateNetworks, development: false, limit));

    [Fact]
    public async Task OneHopTakesTheAddressTheIngressSawAndIgnoresWhatTheClientSent()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false), Ingress, $"{Spoofed}, {Client}", "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
        context.Request.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task TwoHopsReachTheClientBehindTheGatewayAndTheIngress()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false, "2"), Ingress, $"{Client}, {GatewayCopy}", "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
        context.Request.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task TwoHopsStillReachTheClientWhenTheIngressAddsNothing()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false, "2"), Ingress, Client, "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
    }

    [Fact]
    public async Task TwoHopsReadNoMoreThanTwoAddresses()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false, "2"), Ingress, $"{Spoofed}, {Client}, {GatewayCopy}", "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
    }

    [Fact]
    public async Task TwoHopsStopAtTheFirstPublicAddress()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false, "2"), Ingress, $"{Spoofed}, {Client}", "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
        context.Request.Headers["X-Forwarded-For"].ToString().ShouldBe(Spoofed);
    }

    [Fact]
    public async Task APublicCallerIsNeverTrustedAsAProxy()
    {
        var context = await ForwardAsync(Options(PrivateNetworks, development: false, "2"), Client, Spoofed, "https");

        context.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(Client));
        context.Request.Scheme.ShouldBe("http");
    }

    private static async Task<HttpContext> ForwardAsync(ForwardedHeadersOptions options, string peer, string forwardedFor, string forwardedProto)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = forwardedProto;
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Microsoft.Extensions.Options.Options.Create(options));
        await middleware.Invoke(context);
        return context;
    }

    private static ForwardedHeadersOptions Options(string[] networks, bool development, string? forwardLimit = null)
    {
        var settings = networks
            .Select((network, index) => new KeyValuePair<string, string?>($"{Section}:{TrustedForwarding.NetworksKey}:{index}", network))
            .Concat(forwardLimit is null ? [] : [new KeyValuePair<string, string?>($"{Section}:{TrustedForwarding.ForwardLimitKey}", forwardLimit)]);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var services = new ServiceCollection().AddTrustedForwarding(configuration, Section, development).BuildServiceProvider();
        return services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }
}
