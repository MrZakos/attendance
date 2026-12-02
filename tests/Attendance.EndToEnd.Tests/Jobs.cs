using Aspire.Hosting.Testing;
using Attendance.Application.Jobs;
using Attendance.Infrastructure.Jobs;
using Attendance.Worker;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Attendance.EndToEnd.Tests;

internal static class Jobs
{
    public const string LockKeyPrefix = "attendance:jobs:";

    public static async Task<ServiceProvider> ServicesAsync(AppHostFixture fixture, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var redis = ConfigurationOptions.Parse(
            await fixture.Application.GetConnectionStringAsync("redis", cancellationToken)
                ?? throw new InvalidOperationException("Redis has no connection string."));
        redis.AbortOnConnectFail = false;
        return new ServiceCollection()
            .AddLogging()
            .AddMetrics()
            .AddSingleton(clock)
            .AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis))
            .AddJobs(fixture.WorkerConnectionString())
            .AddRedisJobLock()
            .BuildServiceProvider(validateScopes: true);
    }

    public static IJob Named(this IServiceProvider services, string name) =>
        services.GetServices<IJob>().Single(job => string.Equals(job.Name, name, StringComparison.Ordinal));
}
