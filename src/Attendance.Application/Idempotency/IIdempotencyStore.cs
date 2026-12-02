namespace Attendance.Application.Idempotency;

public interface IIdempotencyStore
{
    Task<IdempotencyClaimResult> ClaimAsync(IdempotencyRequest request, CancellationToken cancellationToken);

    void StageCompletion(IdempotencyRequest request, IdempotencyResponse response);

    Task<bool> CompleteWithoutChangesAsync(IdempotencyRequest request, IdempotencyResponse response, CancellationToken cancellationToken);

    Task ReleaseAsync(IdempotencyRequest request, CancellationToken cancellationToken);

    Task<IdempotencyResponse?> CompletedAnswerAsync(IdempotencyRequest request, CancellationToken cancellationToken);
}
