using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Attendance.Gateway.Tests;

public sealed class GatewayHost : IAsyncDisposable
{
    public const string NobodyTrusted = "192.0.2.0/24";
    private readonly WebApplication _app;

    private GatewayHost(WebApplication app, StubApi api)
    {
        _app = app;
        Api = api;
    }

    public StubApi Api { get; }

    public Uri Address => new(_app.Urls.First());

    public IServiceProvider Services => _app.Services;

    public static async Task<GatewayHost> StartAsync(
        GatewayLimits limits,
        CancellationToken cancellationToken,
        string trustedNetwork = NobodyTrusted,
        string environment = "Production")
    {
        ArgumentNullException.ThrowIfNull(limits);

        var api = await StubApi.StartAsync(cancellationToken);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [GatewayRegistration.ApiAddressKey] = api.Address.ToString(),
            [$"{GatewayRegistration.TrustedNetworksKey}:0"] = trustedNetwork,
            [Key(nameof(GatewayLimits.TokensPerAddress))] = Text(limits.TokensPerAddress),
            [Key(nameof(GatewayLimits.TokensPerPeriod))] = Text(limits.TokensPerPeriod),
            [Key(nameof(GatewayLimits.TokenPeriod))] = limits.TokenPeriod.ToString("c", CultureInfo.InvariantCulture),
            [Key(nameof(GatewayLimits.ConcurrentRequests))] = Text(limits.ConcurrentRequests),
            [Key(nameof(GatewayLimits.ConcurrentRequestsPerAddress))] = Text(limits.ConcurrentRequestsPerAddress),
            [Key(nameof(GatewayLimits.MaxRequestBodyBytes))] = Text(limits.MaxRequestBodyBytes),
            [Key(nameof(GatewayLimits.MinRequestBodyBytesPerSecond))] = Text(limits.MinRequestBodyBytesPerSecond),
            [Key(nameof(GatewayLimits.RequestTimeout))] = limits.RequestTimeout.ToString("c", CultureInfo.InvariantCulture),
            [Key(nameof(GatewayLimits.ImportRequestTimeout))] = limits.ImportRequestTimeout.ToString("c", CultureInfo.InvariantCulture),
        });
        builder.AddServiceDefaults();
        builder.AddGateway();
        var app = builder.Build();
        app.MapGateway();
        await app.StartAsync(cancellationToken);
        return new GatewayHost(app, api);
    }

    public HttpClient ClientFrom(string localAddress)
    {
        var local = IPAddress.Parse(localAddress);
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (context, cancellationToken) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    socket.Bind(new IPEndPoint(local, 0));
                    await socket.ConnectAsync(context.DnsEndPoint, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        return new HttpClient(handler) { BaseAddress = Address };
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await Api.DisposeAsync();
    }

    private static string Key(string name) => $"{GatewayLimits.SectionName}:{name}";

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
