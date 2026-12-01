namespace Attendance.Api.RateLimiting;

public sealed class ClockAction
{
    private ClockAction()
    {
    }

    public static ClockAction Instance { get; } = new();
}
