using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.MigrationService;

internal sealed partial class DatabaseMigrator(
    AttendanceDbContext context,
    ApiLoginBootstrapper apiLogin,
    ILogger<DatabaseMigrator> logger)
{
    private readonly ILogger<DatabaseMigrator> _logger = logger;

    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
            await context.Database.MigrateAsync(cancellationToken);
            LogMigrated(pending);

            await apiLogin.EnsureAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is up to date; {Count} migrations applied")]
    private partial void LogMigrated(int count);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Database migration failed")]
    private partial void LogFailed(Exception exception);
}
