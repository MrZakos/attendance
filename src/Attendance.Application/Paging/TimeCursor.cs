using System.Globalization;

namespace Attendance.Application.Paging;

public static class TimeCursor
{
    public static string Encode(DateTimeOffset at, Guid id) => string.Create(CultureInfo.InvariantCulture, $"{at.UtcTicks}_{id:N}");

    public static bool TryDecode(string text, out DateTimeOffset at, out Guid id)
    {
        ArgumentNullException.ThrowIfNull(text);

        at = default;
        id = default;
        var parts = text.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out id))
        {
            return false;
        }

        at = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}
