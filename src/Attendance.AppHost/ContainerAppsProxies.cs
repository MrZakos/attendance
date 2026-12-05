using System.Globalization;

namespace Attendance.AppHost;

internal static class ContainerAppsProxies
{
    public const string GatewaySection = "Ingress";
    public const string ApiSection = "Gateway";
    public const int GatewayHops = 1;
    public const int ApiHops = 2;

    public static readonly string[] PrivateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10"];

    public static IResourceBuilder<T> TrustingContainerAppsProxies<T>(this IResourceBuilder<T> app, string section, int hops)
        where T : IResourceWithEnvironment
    {
        for (var index = 0; index < PrivateNetworks.Length; index++)
        {
            app.WithEnvironment($"{section}__TrustedNetworks__{index.ToString(CultureInfo.InvariantCulture)}", PrivateNetworks[index]);
        }

        return app.WithEnvironment($"{section}__ForwardLimit", hops.ToString(CultureInfo.InvariantCulture));
    }
}
