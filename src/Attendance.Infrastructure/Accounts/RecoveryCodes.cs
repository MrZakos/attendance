namespace Attendance.Infrastructure.Accounts;

public static class RecoveryCodes
{
    public const int LongestAccepted = 32;

    public static string Normalize(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return string.Concat(code.Where(character => !char.IsWhiteSpace(character) && character != '-')).ToUpperInvariant();
    }
}
