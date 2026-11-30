using System.Diagnostics.Metrics;
using Attendance.Infrastructure.TimeSources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Infrastructure.Tests;

internal static class TimeSourceServices
{
    public static ServiceProvider Build(HttpMessageHandler? handler, string requestTimeout = "00:00:01.5", Action<IServiceCollection>? before = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["TimeSources:RequestTimeout"] = requestTimeout,
            })
            .Build();

        var services = new ServiceCollection();
        before?.Invoke(services);
        services.AddTimeSources(configuration);
        services.AddSingleton<IMeterFactory, TestMeterFactory>();

        if (handler is not null)
        {
            services.AddHttpClient(TimeNowSource.ProviderName).ConfigurePrimaryHttpMessageHandler(() => handler);
            services.AddHttpClient(TimeFooSource.ProviderName).ConfigurePrimaryHttpMessageHandler(() => handler);
        }

        return services.BuildServiceProvider();
    }
}
