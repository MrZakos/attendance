using Microsoft.AspNetCore.HttpOverrides;

namespace Attendance.Api.Hosting;

public static class GatewayForwarding
{
    public const string TrustedNetworksKey = "Gateway:TrustedNetworks";

    public static IServiceCollection AddGatewayForwarding(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var trusted = configuration.GetSection(TrustedNetworksKey).Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (var network in trusted)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }
}
