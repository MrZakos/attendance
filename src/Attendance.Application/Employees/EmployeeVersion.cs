namespace Attendance.Application.Employees;

public static class EmployeeVersion
{
    private const char Separator = '.';

    public static string Of(string employee, string account) => $"{employee}{Separator}{account}";

    public static (string Employee, string Account) Split(string? version) =>
        version?.Split(Separator) is [var employee, var account] ? (employee, account) : (string.Empty, string.Empty);
}
