namespace Attendance.Application.Accounts;

public sealed record IssuedActivationCode(string Code, DateTimeOffset ExpiresAt);
