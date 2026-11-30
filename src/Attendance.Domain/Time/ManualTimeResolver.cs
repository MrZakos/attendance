using NodaTime;

namespace Attendance.Domain.Time;

public static class ManualTimeResolver
{
    public static ManualTimeResolution Resolve(LocalDateTime localTime, DateTimeZone zone, Offset? statedOffset)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var mapping = zone.MapLocal(localTime);

        return mapping.Count switch
        {
            0 => new SkippedLocalTime(localTime),
            1 => ResolveSingle(localTime, mapping.Single(), statedOffset),
            _ => ResolveRepeated(localTime, mapping.First(), mapping.Last(), statedOffset),
        };
    }

    private static ManualTimeResolution ResolveSingle(LocalDateTime localTime, ZonedDateTime only, Offset? statedOffset) =>
        statedOffset is { } stated && stated != only.Offset
            ? new OffsetNotValidForLocalTime(localTime, stated)
            : new ResolvedManualTime(only.ToDateTimeOffset());

    private static ManualTimeResolution ResolveRepeated(LocalDateTime localTime, ZonedDateTime earlier, ZonedDateTime later, Offset? statedOffset)
    {
        if (statedOffset is not { } stated)
        {
            return new AmbiguousLocalTime(localTime, earlier.Offset, later.Offset);
        }

        if (stated == earlier.Offset)
        {
            return new ResolvedManualTime(earlier.ToDateTimeOffset());
        }

        return stated == later.Offset
            ? new ResolvedManualTime(later.ToDateTimeOffset())
            : new OffsetNotValidForLocalTime(localTime, stated);
    }
}
