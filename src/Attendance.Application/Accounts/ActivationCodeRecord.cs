namespace Attendance.Application.Accounts;

public sealed record ActivationCodeRecord(DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt, DateTimeOffset? RevokedAt);
