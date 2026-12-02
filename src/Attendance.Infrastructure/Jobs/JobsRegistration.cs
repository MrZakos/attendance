using Attendance.Application.Jobs;
using Attendance.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Attendance.Infrastructure.Jobs;

public static class JobsRegistration
{
    public static IServiceCollection AddJobs(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddPersistence(connectionString);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<JobMetrics>();
        services.AddSingleton<JobRunner>();
        services.AddSingleton<IJob, MissingClockOutSweep>();
        services.AddSingleton<IJob, IdempotencyCleanup>();
        return services;
    }
}
