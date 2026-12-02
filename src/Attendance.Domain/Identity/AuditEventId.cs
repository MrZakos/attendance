namespace Attendance.Domain.Identity;

public readonly record struct AuditEventId(Guid Value) : IComparable<AuditEventId>
{
    public static bool operator <(AuditEventId left, AuditEventId right) => left.CompareTo(right) < 0;

    public static bool operator >(AuditEventId left, AuditEventId right) => left.CompareTo(right) > 0;

    public static bool operator <=(AuditEventId left, AuditEventId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(AuditEventId left, AuditEventId right) => left.CompareTo(right) >= 0;

    public int CompareTo(AuditEventId other) => SqlOrder.Compare(Value, other.Value);
}
