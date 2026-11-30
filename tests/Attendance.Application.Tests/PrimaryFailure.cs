namespace Attendance.Application.Tests;

public enum PrimaryFailure
{
    HttpError,
    TimedOut,
    RateLimited,
    OffsetAgainstTheIanaRules,
    LocalAndUtcDisagree,
    ServedFromACache,
    AnsweredForAnotherZone,
}
