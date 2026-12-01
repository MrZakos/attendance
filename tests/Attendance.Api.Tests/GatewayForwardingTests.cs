using System.Net;
using Attendance.Api.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Tests;

public sealed class GatewayForwardingTests
{
    [Fact]
    public void TheApiReadsTheClientAddressAndSchemeFromTheGatewayOnly()
    {
        var options = Options(new Dictionary<string, string?>(StringComparer.Ordinal));

        options.ForwardedHeaders.ShouldBe(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
        options.KnownIPNetworks.ShouldContain(network => network.Contains(IPAddress.Loopback));
        options.KnownIPNetworks.ShouldNotContain(network => network.Contains(IPAddress.Parse("203.0.113.9")));
    }

    [Fact]
    public void ConfiguredNetworksAreTrustedToo()
    {
        var options = Options(new Dictionary<string, string?>(StringComparer.Ordinal) { [$"{GatewayForwarding.TrustedNetworksKey}:0"] = "10.20.0.0/16" });

        options.KnownIPNetworks.ShouldContain(network => network.Contains(IPAddress.Parse("10.20.3.4")));
    }

    private static ForwardedHeadersOptions Options(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var services = new ServiceCollection().AddGatewayForwarding(configuration).BuildServiceProvider();
        return services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
    }
}
