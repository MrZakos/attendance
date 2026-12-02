namespace Attendance.Domain.Identity;

public readonly record struct ShiftId(Guid Value) : IComparable<ShiftId>
{
    public static bool operator <(ShiftId left, ShiftId right) => left.CompareTo(right) < 0;

    public static bool operator >(ShiftId left, ShiftId right) => left.CompareTo(right) > 0;

    public static bool operator <=(ShiftId left, ShiftId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ShiftId left, ShiftId right) => left.CompareTo(right) >= 0;

    public int CompareTo(ShiftId other) => Value.CompareTo(other.Value);
}
