namespace Attendance.Infrastructure.Accounts;

public sealed record ActivationRefused(AttendanceUser? User = null) : ActivationResult;
