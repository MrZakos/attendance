namespace Attendance.Domain.Time;

public static class WorkDates
{
    public static DateOnly Of(ClockTime clockIn)
    {
        ArgumentNullException.ThrowIfNull(clockIn);

        return DateOnly.FromDateTime(clockIn.Moment.DateTime);
    }
}
