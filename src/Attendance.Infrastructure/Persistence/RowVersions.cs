namespace Attendance.Infrastructure.Persistence;

internal static class RowVersions
{
    public static string Encode(byte[] version) => Convert.ToBase64String(version);

    public static bool Matches(byte[] current, string? expected)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (expected is null)
        {
            return false;
        }

        var bytes = new byte[expected.Length];
        return Convert.TryFromBase64String(expected, bytes, out var written) && bytes.AsSpan(0, written).SequenceEqual(current);
    }
}
