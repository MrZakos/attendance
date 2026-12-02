using Attendance.Application.Jobs;
using StackExchange.Redis;

namespace Attendance.Worker;

internal sealed class RedisJobLock(IConnectionMultiplexer redis, ILogger<RedisJobLock> logger) : IJobLock
{
    public const string KeyPrefix = "attendance:jobs:";

    public async Task<JobLockResult> TryAcquireAsync(string job, TimeSpan time, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(job);

        var key = new RedisKey(KeyPrefix + job);
        var token = Guid.NewGuid().ToString("N");
        try
        {
            var database = redis.GetDatabase();
            return await database.StringSetAsync(key, token, time, When.NotExists)
                ? new JobLockAcquired(new RedisJobLease(database, key, token, logger))
                : new JobLockHeld();
        }
        catch (Exception exception) when (exception is RedisConnectionException or RedisTimeoutException)
        {
            return new JobLockUnavailable(exception.GetType().Name);
        }
    }
}
