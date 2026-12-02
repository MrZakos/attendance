using Attendance.Application.Jobs;

namespace Attendance.Worker;

public static class JobLockRegistration
{
    public static IServiceCollection AddRedisJobLock(this IServiceCollection services) =>
        services.AddSingleton<IJobLock, RedisJobLock>();
}
