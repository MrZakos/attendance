using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Attendance.MigrationService;

internal sealed partial class DatabaseMigrator(
    TenantDbContextFactory companies,
    IDbContextFactory<AccountsDbContext> accounts,
    ApiLoginBootstrapper apiLogin,
    OperatorBootstrapper operators,
    DemoAccounts demo,
    IOptions<DemoOptions> demoOptions,
    ILogger<DatabaseMigrator> logger)
{
    private readonly ILogger<DatabaseMigrator> _logger = logger;

    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using (var attendance = companies.CreateFor(default))
            {
                await MigrateAsync(attendance, cancellationToken);
            }

            await using (var accountsDatabase = await accounts.CreateDbContextAsync(cancellationToken))
            {
                await MigrateAsync(accountsDatabase, cancellationToken);
            }

            await apiLogin.EnsureAsync(cancellationToken);
            await operators.EnsureAsync(cancellationToken);
            if (demoOptions.Value.Enabled)
            {
                await demo.EnsureAsync(cancellationToken);
            }
            else
            {
                await demo.RetireAsync(cancellationToken);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception);
            return false;
        }
    }

    private async Task MigrateAsync(DbContext context, CancellationToken cancellationToken)
    {
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
        await context.Database.MigrateAsync(cancellationToken);
        LogMigrated(context.GetType().Name, pending);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Context} is up to date; {Count} migrations applied")]
    private partial void LogMigrated(string context, int count);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Database migration failed")]
    private partial void LogFailed(Exception exception);
}
