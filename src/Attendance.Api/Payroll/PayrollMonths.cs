using System.Globalization;
using Attendance.Application.Audit.ListAuditEvents;

namespace Attendance.Api.Payroll;

public static class PayrollMonths
{
    public static string MonthRule =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Give the month as yyyy-MM between {ListAuditEventsHandler.EarliestDay.Year} and {ListAuditEventsHandler.LatestDay.Year}.");

    public static string YearRule =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Give a year between {ListAuditEventsHandler.EarliestDay.Year} and {ListAuditEventsHandler.LatestDay.Year}.");

    public static bool IsYear(int year) => year >= ListAuditEventsHandler.EarliestDay.Year && year <= ListAuditEventsHandler.LatestDay.Year;

    public static bool TryParse(string? text, out DateOnly first)
    {
        first = default;
        if (text is not { Length: 7 }
            || text[4] != '-'
            || !int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            || !int.TryParse(text.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var month)
            || !IsYear(year)
            || month is < 1 or > 12)
        {
            return false;
        }

        first = new DateOnly(year, month, 1);
        return true;
    }

    public static string Text(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
