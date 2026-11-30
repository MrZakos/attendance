namespace Attendance.Domain.Time;

public sealed record MonthRange(DateTimeOffset StartInclusive, DateTimeOffset EndExclusive)
{
    public TimeSpan Length => EndExclusive - StartInclusive;
}
