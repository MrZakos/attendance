using System.Globalization;
using Attendance.Application.TimeSources;

namespace Attendance.Application.Tests;

internal static class Readings
{
    public const string Zurich = "Europe/Zurich";
    public const string Primary = "time.now";
    public const string Fallback = "time.foo";
    public const string Winter = "2026-11-30T17:48:42.850+01:00";

    public static readonly DateTimeOffset ServerStart = new(2026, 11, 30, 16, 48, 42, TimeSpan.Zero);

    public static DateTimeOffset At(string isoWithOffset) =>
        DateTimeOffset.Parse(isoWithOffset, CultureInfo.InvariantCulture, DateTimeStyles.None);

    public static TimeSourceAnswered Answer(
        string provider,
        string local,
        TimeSpan? serverSkew = null,
        string? utc = null,
        TimeSpan? cacheAge = null,
        string zone = Zurich)
    {
        var localTime = At(local);
        var utcTime = utc is null ? localTime.ToUniversalTime() : At(utc);
        var sentAt = utcTime - (serverSkew ?? TimeSpan.Zero);

        return new TimeSourceAnswered(new TimeReading(provider, zone, localTime, utcTime, sentAt, TimeSpan.Zero, cacheAge, "{}"));
    }
}
