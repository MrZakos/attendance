namespace Attendance.Api.RateLimiting;

public sealed class ClockingLimits
{
    public const string SectionName = "Clocking";

    public int ActionsPerUserPerMinute { get; set; } = 30;

    public int ActionsPerCompanyPerMinute { get; set; } = 1200;
}
