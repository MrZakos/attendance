namespace Attendance.Application.Employees;

public static class PersonnelNumbers
{
    public const int Longest = 50;

    public static string? Clean(string? number) =>
        number?.Trim() is { Length: > 0 and <= Longest } trimmed && IsWellFormed(trimmed) ? trimmed : null;

    public static bool IsWellFormed(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return number.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or '/')
            && number.Any(char.IsAsciiLetterOrDigit);
    }
}
