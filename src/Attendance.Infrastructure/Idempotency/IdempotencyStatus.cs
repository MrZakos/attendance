namespace Attendance.Infrastructure.Idempotency;

internal enum IdempotencyStatus
{
    InProgress = 0,
    Completed = 1,
}
