using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ShiftCursor(DateTimeOffset Start, ShiftId Shift)
{
    public static ShiftCursor After(ListedShift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return new ShiftCursor(shift.Shift.Start.Moment, shift.Shift.Id);
    }

    public static bool TryDecode(string text, [NotNullWhen(true)] out ShiftCursor? cursor)
    {
        ArgumentNullException.ThrowIfNull(text);

        cursor = null;
        var parts = text.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return false;
        }

        cursor = new ShiftCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new ShiftId(id));
        return true;
    }

    public string Encode() => string.Create(CultureInfo.InvariantCulture, $"{Start.UtcTicks}_{Shift.Value:N}");
}
