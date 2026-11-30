using Attendance.Application.TimeSources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Attendance.Infrastructure.TimeSources;

public static class TimeSourceRegistration
{
    private const int MaxResponseBytes = 64 * 1024;

    public static IServiceCollection AddTimeSources(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<TimeSourceOptions>()
            .Bind(configuration.GetSection(TimeSourceOptions.SectionName))
            .Validate(options => options.RequestTimeout > TimeSpan.Zero, "TimeSources:RequestTimeout must be positive.")
            .ValidateOnStart();
        services.AddOptions<TrustedClockOptions>()
            .Bind(configuration.GetSection(TrustedClockOptions.SectionName))
            .Validate(options => options.MaxServerSkew > TimeSpan.Zero && options.FailuresBeforeRest > 0, "TrustedClock settings must be positive.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<TrustedClockOptions>>().Value);
        services.TryAddSingleton(TimeProvider.System);

        AddTimeSourceClient(services, TimeNowSource.ProviderName, options => options.TimeNowBaseAddress);
        AddTimeSourceClient(services, TimeFooSource.ProviderName, options => options.TimeFooBaseAddress);

        services.AddSingleton<TimeNowSource>();
        services.AddSingleton<TimeFooSource>();
        services.AddSingleton(provider => new TimeSourceChain(
            [provider.GetRequiredService<TimeNowSource>(), provider.GetRequiredService<TimeFooSource>()]));
        services.AddSingleton<TimeSourceHealth>();
        services.AddSingleton<TimeSourceMetrics>();
        services.AddSingleton<ITrustedClock, TrustedClock>();

        return services;
    }

    private static void AddTimeSourceClient(IServiceCollection services, string name, Func<TimeSourceOptions, Uri> baseAddress) =>
        services.AddHttpClient(name, (provider, client) =>
            {
                client.BaseAddress = baseAddress(provider.GetRequiredService<IOptions<TimeSourceOptions>>().Value);
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.MaxResponseContentBufferSize = MaxResponseBytes;
            })
            .RemoveAllResilienceHandlers();
}
