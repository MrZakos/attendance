namespace Attendance.Application.Idempotency;

public sealed record IdempotencyReplay(IdempotencyResponse Response) : IdempotencyClaimResult;
