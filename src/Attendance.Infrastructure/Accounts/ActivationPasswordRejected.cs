namespace Attendance.Infrastructure.Accounts;

public sealed record ActivationPasswordRejected(IReadOnlyList<string> Problems) : ActivationResult;
