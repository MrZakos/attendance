namespace Attendance.Infrastructure.Idempotency;

internal sealed record IdempotencyClaimRow(
    string RequestHash,
    Guid ClaimToken,
    byte Status,
    int? ResponseStatusCode,
    string? ResponseBody);
