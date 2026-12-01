namespace Attendance.Application.Employees;

public static class EmployeeNames
{
    public const int LongestDisplayName = 200;

    public static string? Clean(string? displayName) => PlainText.Clean(displayName, LongestDisplayName);
}
