using System.Globalization;

namespace Attendance.Api.Payroll;

public sealed record PayrollRow(string Kind, string PersonnelNumber, string DisplayName, DateOnly Date, TimeOnly? Start, TimeOnly? End, decimal Hours, string Flags)
{
    public static IReadOnlyList<string> Columns { get; } = ["kind", "personnelNumber", "displayName", "date", "start", "end", "hours", "flags"];

    public string DateText => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string StartText => Start?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;

    public string EndText => End?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;

    public string HoursText => Hours.ToString("0.00", CultureInfo.InvariantCulture);
}
