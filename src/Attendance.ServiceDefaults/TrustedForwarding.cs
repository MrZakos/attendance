using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using IPNetwork = System.Net.IPNetwork;

namespace Attendance.ServiceDefaults;

public static class TrustedForwarding
{
    public const string NetworksKey = "TrustedNetworks";
    public const string ForwardLimitKey = "ForwardLimit";
    private const int MostHops = 2;
    private static readonly IPNetwork[] Loopback = [IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("::1/128")];

    public static IServiceCollection AddTrustedForwarding(this IServiceCollection services, IConfiguration configuration, string section, bool development)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var proxies = configuration.GetSection(section);
        var configured = proxies.GetSection(NetworksKey).Get<string[]>() ?? [];
        if (configured.Length == 0 && !development)
        {
            throw new InvalidOperationException($"{section}:{NetworksKey} must name the network of the proxy in front of this service.");
        }

        var hops = proxies.GetValue(ForwardLimitKey, 1);
        if (hops is < 1 or > MostHops)
        {
            throw new InvalidOperationException($"{section}:{ForwardLimitKey} must be 1 or {MostHops}.");
        }

        var trusted = configured.Length == 0 ? Loopback : [.. configured.Select(network => IPNetwork.Parse(network))];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = hops;
            options.RequireHeaderSymmetry = false;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var network in trusted)
            {
                options.KnownIPNetworks.Add(network);
            }
        });
        return services;
    }
}
