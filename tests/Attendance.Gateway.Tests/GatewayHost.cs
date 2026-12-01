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
    private readonly WebApplication _app;

    private GatewayHost(WebApplication app, StubApi api)
    {
        _app = app;
        Api = api;
    }

    public StubApi Api { get; }

    public Uri Address => new(_app.Urls.First());

    public static async Task<GatewayHost> StartAsync(GatewayLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);

        var api = await StubApi.StartAsync(cancellationToken);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [GatewayRegistration.ApiAddressKey] = api.Address.ToString(),
            [$"{GatewayLimits.SectionName}:{nameof(GatewayLimits.TokensPerAddress)}"] = Text(limits.TokensPerAddress),
            [$"{GatewayLimits.SectionName}:{nameof(GatewayLimits.TokensPerSecond)}"] = Text(limits.TokensPerSecond),
            [$"{GatewayLimits.SectionName}:{nameof(GatewayLimits.ConcurrentRequests)}"] = Text(limits.ConcurrentRequests),
            [$"{GatewayLimits.SectionName}:{nameof(GatewayLimits.MaxRequestBodyBytes)}"] = Text(limits.MaxRequestBodyBytes),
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

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
