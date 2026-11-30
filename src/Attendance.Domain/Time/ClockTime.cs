namespace Attendance.Domain.Time;

public sealed record ClockTime(DateTimeOffset Moment, ClockTimeSource Source, string Origin)
{
    public static ClockTime External(DateTimeOffset moment, string provider) => new(moment, ClockTimeSource.External, provider);

    public static ClockTime Manual(DateTimeOffset moment, string author) => new(moment, ClockTimeSource.Manual, author);
}
