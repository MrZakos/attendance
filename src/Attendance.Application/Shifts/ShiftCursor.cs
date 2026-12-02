using System.Diagnostics.CodeAnalysis;
using Attendance.Application.Paging;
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
        cursor = TimeCursor.TryDecode(text, out var start, out var id) ? new ShiftCursor(start, new ShiftId(id)) : null;
        return cursor is not null;
    }

    public string Encode() => TimeCursor.Encode(Start, Shift.Value);
}
