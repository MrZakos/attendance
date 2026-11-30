namespace Attendance.Application.TimeSources;

public sealed record TimeReading(
    string Provider,
    string ZoneId,
    DateTimeOffset LocalTime,
    DateTimeOffset UtcTime,
    DateTimeOffset RequestSentAt,
    TimeSpan RoundTrip,
    TimeSpan? CacheAge,
    string RawResponse);
