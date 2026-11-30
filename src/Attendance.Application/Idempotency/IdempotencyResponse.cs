namespace Attendance.Application.Idempotency;

public sealed record IdempotencyResponse(int StatusCode, string Body);
