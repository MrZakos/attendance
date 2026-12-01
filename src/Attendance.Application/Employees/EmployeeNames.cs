namespace Attendance.Application.Employees;

public static class EmployeeNames
{
    public const int LongestDisplayName = 200;

    public static string? Clean(string? displayName) =>
        displayName?.Trim() is { Length: > 0 and <= LongestDisplayName } trimmed && !trimmed.Any(char.IsControl) ? trimmed : null;
}
