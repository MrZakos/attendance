namespace Attendance.Application.Jobs;

public static class JobOutcomes
{
    public const string Completed = "completed";
    public const string LockHeld = "lock-held";
    public const string LockUnavailable = "lock-unavailable";
    public const string TimedOut = "timed-out";
    public const string Failed = "failed";

    public static IReadOnlyList<string> All { get; } = [Completed, LockHeld, LockUnavailable, TimedOut, Failed];
}
