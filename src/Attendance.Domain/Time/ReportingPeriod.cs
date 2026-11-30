using NodaTime;

namespace Attendance.Domain.Time;

public static class ReportingPeriod
{
    public static MonthRange ForMonth(YearMonth month, DateTimeZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var firstDay = month.OnDayOfMonth(1);
        var start = zone.AtStartOfDay(firstDay);
        var end = zone.AtStartOfDay(firstDay.PlusMonths(1));

        return new MonthRange(start.ToDateTimeOffset(), end.ToDateTimeOffset());
    }
}
