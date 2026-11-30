using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Attendance.Infrastructure.Persistence;

internal sealed class DatabaseHealthCheck(TenantDbContextFactory contexts) : IHealthCheck
{
    public const string Name = "database";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var database = contexts.CreateFor(default);
        return await database.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "The database cannot be reached.");
    }
}
