namespace Attendance.Application.Clocking;

public sealed record ClockRejected(int Status, string Code, string Title, TimeSpan? RetryAfter) : ClockOutcome;
