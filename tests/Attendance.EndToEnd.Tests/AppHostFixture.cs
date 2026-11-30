using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(10);
    private DistributedApplication? _application;

    public DistributedApplication Application =>
        _application ?? throw new InvalidOperationException("The AppHost has not started.");

    public async ValueTask InitializeAsync()
    {
        using var startup = new CancellationTokenSource(StartupTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(startup.Token);
        _application = await builder.BuildAsync(startup.Token);
        await _application.StartAsync(startup.Token);
        await _application.ResourceNotifications.WaitForResourceHealthyAsync("api", startup.Token);
        await _application.ResourceNotifications.WaitForResourceHealthyAsync("worker", startup.Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }
}
