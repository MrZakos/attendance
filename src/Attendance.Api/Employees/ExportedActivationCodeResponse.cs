namespace Attendance.Api.Employees;

public sealed record ExportedActivationCodeResponse(DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt, DateTimeOffset? RevokedAt);
