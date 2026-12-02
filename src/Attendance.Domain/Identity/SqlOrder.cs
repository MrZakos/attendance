using System.Data.SqlTypes;

namespace Attendance.Domain.Identity;

internal static class SqlOrder
{
    public static int Compare(Guid left, Guid right) => new SqlGuid(left).CompareTo(new SqlGuid(right));
}
