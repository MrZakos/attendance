namespace Attendance.Api.Payroll;

public static class PayrollSample
{
    public const string ShiftKind = "shift";
    public const string DayKind = "day";
    public const int WorkDays = 3;

    private static readonly (TimeOnly Start, TimeOnly End)[] SplitDay = [(new(8, 0), new(12, 0)), (new(13, 0), new(17, 0))];
    private static readonly (TimeOnly Start, TimeOnly End)[] LongDay = [(new(7, 30), new(16, 0))];
    private static readonly string[] LongDayFlags = [string.Empty, "corrected", "manual"];

    public static IReadOnlyList<PayrollRow> For(DateOnly month)
    {
        var days = Weekdays(month).Take(WorkDays).ToArray();
        var rows = new List<PayrollRow>();
        foreach (var day in days)
        {
            AddDay(rows, "SAMPLE-001", "Anna Muster", day, SplitDay, string.Empty);
        }

        for (var index = 0; index < days.Length; index++)
        {
            AddDay(rows, "SAMPLE-002", "Beat Beispiel", days[index], LongDay, LongDayFlags[index]);
        }

        return rows;
    }

    private static void AddDay(List<PayrollRow> rows, string personnelNumber, string displayName, DateOnly day, (TimeOnly Start, TimeOnly End)[] shifts, string flags)
    {
        var total = 0m;
        foreach (var (start, end) in shifts)
        {
            var hours = decimal.Round((decimal)(end - start).Ticks / TimeSpan.TicksPerHour, 2);
            total += hours;
            rows.Add(new PayrollRow(ShiftKind, personnelNumber, displayName, day, start, end, hours, flags));
        }

        rows.Add(new PayrollRow(DayKind, personnelNumber, displayName, day, null, null, total, string.Empty));
    }

    private static IEnumerable<DateOnly> Weekdays(DateOnly month)
    {
        for (var day = month; day.Month == month.Month; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                yield return day;
            }
        }
    }
}
