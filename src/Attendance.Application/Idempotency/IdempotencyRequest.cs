using Attendance.Domain.Identity;

namespace Attendance.Application.Idempotency;

public sealed record IdempotencyRequest(UserId UserId, Guid Key, string RequestHash, Guid ClaimToken);
