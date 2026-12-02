using Attendance.Application.Idempotency;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Idempotency;

internal sealed class SqlIdempotencyStore(AttendanceDbContext context) : IIdempotencyStore
{
    public const int RequestHashLength = 64;
    private const int StaleClaimSeconds = 30;
    private const int RetentionHours = 48;
    private const int MaxClaimRounds = 3;

    public async Task<IdempotencyClaimResult> ClaimAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestHash.Length != RequestHashLength)
        {
            throw new ArgumentException($"The request hash must be {RequestHashLength} hexadecimal characters.", nameof(request));
        }

        for (var round = 0; round < MaxClaimRounds; round++)
        {
            if (await ClaimOrReadAsync(request, cancellationToken) is not { } row)
            {
                continue;
            }

            if (row.ClaimToken == request.ClaimToken)
            {
                return new IdempotencyClaimed();
            }

            if (!string.Equals(row.RequestHash, request.RequestHash, StringComparison.Ordinal))
            {
                return new IdempotencyKeyReused();
            }

            return row is { Status: (byte)IdempotencyStatus.Completed, ResponseStatusCode: { } statusCode, ResponseBody: { } body }
                ? new IdempotencyReplay(new IdempotencyResponse(statusCode, body))
                : new IdempotencyInProgress();
        }

        return new IdempotencyInProgress();
    }

    public void StageCompletion(IdempotencyRequest request, IdempotencyResponse response)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        var record = new IdempotencyRecord
        {
            TenantId = context.TenantId,
            UserId = request.UserId,
            Key = request.Key,
            ClaimToken = request.ClaimToken,
        };
        context.IdempotencyRecords.Attach(record);
        record.Status = IdempotencyStatus.Completed;
        record.ResponseStatusCode = response.StatusCode;
        record.ResponseBody = response.Body;
    }

    public async Task<bool> CompleteWithoutChangesAsync(IdempotencyRequest request, IdempotencyResponse response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        var completed = await HeldClaim(request).ExecuteUpdateAsync(
            set => set
                .SetProperty(record => record.Status, IdempotencyStatus.Completed)
                .SetProperty(record => record.ResponseStatusCode, response.StatusCode)
                .SetProperty(record => record.ResponseBody, response.Body),
            cancellationToken);
        return completed == 1;
    }

    public async Task ReleaseAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        await HeldClaim(request).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IdempotencyResponse?> CompletedAnswerAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var completed = await context.IdempotencyRecords.AsNoTracking()
            .Where(record => record.UserId == request.UserId
                && record.Key == request.Key
                && record.ClaimToken == request.ClaimToken
                && record.Status == IdempotencyStatus.Completed)
            .Select(record => new { record.ResponseStatusCode, record.ResponseBody })
            .SingleOrDefaultAsync(cancellationToken);
        return completed is { ResponseStatusCode: { } status, ResponseBody: { } body } ? new IdempotencyResponse(status, body) : null;
    }

    private IQueryable<IdempotencyRecord> HeldClaim(IdempotencyRequest request) =>
        context.IdempotencyRecords.Where(record =>
            record.UserId == request.UserId
            && record.Key == request.Key
            && record.ClaimToken == request.ClaimToken
            && record.Status == IdempotencyStatus.InProgress);

    private async Task<IdempotencyClaimRow?> ClaimOrReadAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        var tenantId = context.TenantId.Value;
        var userId = request.UserId.Value;
        var inProgress = (byte)IdempotencyStatus.InProgress;
        var rows = await context.Database.SqlQuery<IdempotencyClaimRow>($"""
            INSERT INTO [IdempotencyKeys] ([TenantId], [UserId], [Key], [RequestHash], [ClaimToken], [ClaimedAtUtc], [Status], [ExpiresAtUtc])
            SELECT {tenantId}, {userId}, {request.Key}, {request.RequestHash}, {request.ClaimToken}, SYSUTCDATETIME(), {inProgress}, DATEADD(hour, {RetentionHours}, SYSUTCDATETIME())
            WHERE NOT EXISTS (
                SELECT 1 FROM [IdempotencyKeys] WITH (UPDLOCK, HOLDLOCK)
                WHERE [TenantId] = {tenantId} AND [UserId] = {userId} AND [Key] = {request.Key});

            UPDATE [IdempotencyKeys]
            SET [RequestHash] = {request.RequestHash}, [ClaimToken] = {request.ClaimToken}, [ClaimedAtUtc] = SYSUTCDATETIME(), [Status] = {inProgress},
                [ResponseStatusCode] = NULL, [ResponseBody] = NULL, [ExpiresAtUtc] = DATEADD(hour, {RetentionHours}, SYSUTCDATETIME())
            WHERE [TenantId] = {tenantId} AND [UserId] = {userId} AND [Key] = {request.Key} AND [ClaimToken] <> {request.ClaimToken}
                AND ([ExpiresAtUtc] <= SYSUTCDATETIME()
                    OR ([Status] = {inProgress} AND [RequestHash] = {request.RequestHash}
                        AND [ClaimedAtUtc] <= DATEADD(second, -{StaleClaimSeconds}, SYSUTCDATETIME())));

            SELECT [RequestHash], [ClaimToken], [Status], [ResponseStatusCode], [ResponseBody]
            FROM [IdempotencyKeys]
            WHERE [TenantId] = {tenantId} AND [UserId] = {userId} AND [Key] = {request.Key};
            """).ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : rows[0];
    }
}
