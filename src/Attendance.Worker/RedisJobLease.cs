using Attendance.Application.Jobs;
using StackExchange.Redis;

namespace Attendance.Worker;

internal sealed partial class RedisJobLease(IDatabase database, RedisKey key, string token, ILogger logger) : IJobLease
{
    private const string ReleaseScript = """
        if redis.call('get', KEYS[1]) == ARGV[1] then
            return redis.call('del', KEYS[1])
        end
        return 0
        """;

    private readonly ILogger _logger = logger;

    public async ValueTask DisposeAsync()
    {
        try
        {
            await database.ScriptEvaluateAsync(ReleaseScript, [key], [token]);
        }
        catch (Exception exception) when (exception is RedisException)
        {
            LogReleaseFailed(key.ToString(), exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lock {Key} was not released ({Reason}); it expires on its own")]
    private partial void LogReleaseFailed(string key, string reason);
}
