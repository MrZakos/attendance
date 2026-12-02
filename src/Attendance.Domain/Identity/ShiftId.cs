using System.Data.SqlTypes;

namespace Attendance.Domain.Identity;

public readonly record struct ShiftId(Guid Value) : IComparable<ShiftId>
{
    public static bool operator <(ShiftId left, ShiftId right) => left.CompareTo(right) < 0;

    public static bool operator >(ShiftId left, ShiftId right) => left.CompareTo(right) > 0;

    public static bool operator <=(ShiftId left, ShiftId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ShiftId left, ShiftId right) => left.CompareTo(right) >= 0;

    public int CompareTo(ShiftId other) => new SqlGuid(Value).CompareTo(new SqlGuid(other.Value));
}
