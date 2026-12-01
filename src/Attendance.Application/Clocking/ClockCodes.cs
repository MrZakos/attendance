namespace Attendance.Application.Clocking;

public static class ClockCodes
{
    public const int Forbidden = 403;
    public const int Conflict = 409;
    public const int Unprocessable = 422;
    public const int Unavailable = 503;
    public const int Created = 201;
    public const int Ok = 200;
    public const string Recorded = "recorded";
    public const string Replayed = "replayed";
    public const string Failed = "failed";
    public const string IdempotencyKeyRequired = "idempotency-key-required";
    public const string CompanySuspended = "company-suspended";
    public const string NotAnEmployee = "not-an-employee";
    public const string EmployeeInactive = "employee-inactive";
    public const string AlreadyClockedIn = "already-clocked-in";
    public const string NotClockedIn = "not-clocked-in";
    public const string ClockOutPastLimit = "clock-out-past-limit";
    public const string ClockOutBeforeClockIn = "clock-out-before-clock-in";
    public const string RequestInProgress = "request-in-progress";
    public const string ConcurrentChange = "concurrent-change";
    public const string IdempotencyKeyReused = "idempotency-key-reused";
    public const string TimeSourceUnavailable = "time-source-unavailable";
}
