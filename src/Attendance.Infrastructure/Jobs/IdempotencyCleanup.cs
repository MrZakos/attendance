using Attendance.Application.Jobs;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Jobs;

internal sealed partial class IdempotencyCleanup(TenantDbContextFactory contexts, ILogger<IdempotencyCleanup> logger) : IJob
{
    public const int BatchSize = 500;
    private readonly ILogger<IdempotencyCleanup> _logger = logger;
    private int _runs;

    public string Name => JobNames.IdempotencyCleanup;

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public TimeSpan LockTime => TimeSpan.FromMinutes(10);

    public async Task RunAsync(CancellationToken cancellationToken) =>
        await CompanyRuns.ForEachAsync(
            await JobCompanies.ListAsync(contexts, cancellationToken),
            Interlocked.Increment(ref _runs),
            CleanAsync,
            _logger,
            cancellationToken);

    private async Task CleanAsync(TenantId company, CancellationToken cancellationToken)
    {
        await using var db = contexts.CreateFor(company);
        var removed = 0;
        int batch;
        do
        {
            batch = await db.Database.ExecuteSqlAsync(
                $"DELETE TOP ({BatchSize}) FROM [dbo].[IdempotencyKeys] WHERE [TenantId] = {company.Value} AND [ExpiresAtUtc] < SYSUTCDATETIME();",
                cancellationToken);
            removed += batch;
        }
        while (batch == BatchSize);

        if (removed > 0)
        {
            LogRemoved(removed, company.Value);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Removed {Count} expired idempotency keys of company {Company}")]
    private partial void LogRemoved(int count, Guid company);
}
