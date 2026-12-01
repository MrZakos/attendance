using System.Net;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Attendance.Gateway.Tests;

public sealed class TrustedForwardingTests
{
    private const string Key = "Gateway:TrustedNetworks";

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

    private static ForwardedHeadersOptions Options(string[] networks, bool development)
    {
        var settings = networks.Select((network, index) => new KeyValuePair<string, string?>($"{Key}:{index}", network));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var services = new ServiceCollection().AddTrustedForwarding(configuration, Key, development).BuildServiceProvider();
        return services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }
}
