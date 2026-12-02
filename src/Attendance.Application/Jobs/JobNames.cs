namespace Attendance.Application.Jobs;

public static class JobNames
{
    public const string MissingClockOutSweep = "missing-clock-out-sweep";
    public const string IdempotencyCleanup = "idempotency-cleanup";
}
