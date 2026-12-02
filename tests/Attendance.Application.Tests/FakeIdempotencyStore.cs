using Attendance.Application.Idempotency;

namespace Attendance.Application.Tests;

internal sealed class FakeIdempotencyStore : IIdempotencyStore
{
    public IdempotencyClaimResult Claim { get; set; } = new IdempotencyClaimed();

    public IdempotencyResponse? Staged { get; private set; }

    public IdempotencyResponse? CompletedWithoutChanges { get; private set; }

    public bool Released { get; private set; }

    public int Claims { get; private set; }

    public Guid? StagedClaim { get; private set; }

    public Task<IdempotencyResponse?> CompletedAnswerAsync(IdempotencyRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(StagedClaim == request.ClaimToken ? Staged : null);

    public Task<IdempotencyClaimResult> ClaimAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        Claims++;
        return Task.FromResult(Claim);
    }

    public void StageCompletion(IdempotencyRequest request, IdempotencyResponse response)
    {
        Staged = response;
        StagedClaim = request.ClaimToken;
    }

    public bool ClaimStillHeld { get; set; } = true;

    public Task<bool> CompleteWithoutChangesAsync(IdempotencyRequest request, IdempotencyResponse response, CancellationToken cancellationToken)
    {
        CompletedWithoutChanges = response;
        return Task.FromResult(ClaimStillHeld);
    }

    public Task ReleaseAsync(IdempotencyRequest request, CancellationToken cancellationToken)
    {
        Released = true;
        return Task.CompletedTask;
    }
}
