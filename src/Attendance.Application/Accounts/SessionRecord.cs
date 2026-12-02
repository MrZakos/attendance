namespace Attendance.Application.Accounts;

public sealed record SessionRecord(DateTimeOffset SignedInAt, DateTimeOffset ExpiresAt);
