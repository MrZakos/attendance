using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using IPNetwork = System.Net.IPNetwork;

namespace Attendance.ServiceDefaults;

public static class TrustedForwarding
{
    private static readonly IPNetwork[] Loopback = [IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("::1/128")];

    public static IServiceCollection AddTrustedForwarding(this IServiceCollection services, IConfiguration configuration, string networksKey, bool development)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var configured = configuration.GetSection(networksKey).Get<string[]>() ?? [];
        if (configured.Length == 0 && !development)
        {
            throw new InvalidOperationException($"{networksKey} must name the network of the proxy in front of this service.");
        }

        var trusted = configured.Length == 0 ? Loopback : [.. configured.Select(network => IPNetwork.Parse(network))];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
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
