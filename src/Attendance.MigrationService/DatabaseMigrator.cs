using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Demo;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Attendance.MigrationService;

internal sealed partial class DatabaseMigrator(
    TenantDbContextFactory companies,
    IDbContextFactory<AccountsDbContext> accounts,
    LoginBootstrapper logins,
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

            await logins.EnsureAsync(DatabaseLoginOptions.Api, DatabasePrincipals.AppRole, cancellationToken);
            await logins.EnsureAsync(DatabaseLoginOptions.Worker, DatabasePrincipals.JobsRole, cancellationToken);
            await operators.EnsureAsync(cancellationToken);
            await DemoAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(exception);
            return false;
        }
    }

    private async Task DemoAsync(CancellationToken cancellationToken)
    {
        if (!demoOptions.Value.Enabled)
        {
            await demo.RetireAsync(cancellationToken);
            return;
        }

        try
        {
            await demo.EnsureAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogDemoRepairFailed(exception);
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

    [LoggerMessage(Level = LogLevel.Error, Message = "The demo accounts could not be repaired; the next run tries again")]
    private partial void LogDemoRepairFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Database migration failed")]
    private partial void LogFailed(Exception exception);
}
