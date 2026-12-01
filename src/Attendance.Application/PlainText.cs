using System.Globalization;

namespace Attendance.Application;

public static class PlainText
{
    public static string? Clean(string? text, int longest) =>
        text?.Trim() is { Length: > 0 } trimmed && trimmed.Length <= longest && IsPlain(trimmed) ? trimmed : null;

    public static bool IsPlain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return !text.Any(IsRefused);
    }

    private static bool IsRefused(char character) =>
        char.IsControl(character)
        || char.GetUnicodeCategory(character) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        || (int)character is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
