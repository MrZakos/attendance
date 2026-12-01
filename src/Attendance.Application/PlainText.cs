using System.Globalization;

namespace Attendance.Application;

public static class PlainText
{
    public static string? Clean(string? text, int longest) =>
        text?.Trim() is { Length: > 0 } trimmed && trimmed.Length <= longest && IsPlain(trimmed) ? trimmed : null;

    public static string? CleanIdentifier(string? text, int longest) =>
        Clean(text, longest) is { } clean && IsPlainIdentifier(clean) ? clean : null;

    public static bool IsPlain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return !text.Any(IsRefused);
    }

    public static bool IsPlainIdentifier(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return !text.Any(character => IsRefused(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format);
    }

    private static bool IsRefused(char character) =>
        char.IsControl(character)
        || char.GetUnicodeCategory(character) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        || (int)character is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
