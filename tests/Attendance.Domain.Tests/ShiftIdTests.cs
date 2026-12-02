using Attendance.Domain.Identity;

namespace Attendance.Domain.Tests;

public sealed class ShiftIdTests
{
    [Fact]
    public void ShiftIdsCompareInSqlServersOrder()
    {
        var lastGroupSet = new ShiftId(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var firstGroupSet = new ShiftId(Guid.Parse("01000000-0000-0000-0000-000000000000"));

        (lastGroupSet > firstGroupSet).ShouldBeTrue();
        (firstGroupSet < lastGroupSet).ShouldBeTrue();
        lastGroupSet.CompareTo(firstGroupSet).ShouldBeGreaterThan(0);
        lastGroupSet.CompareTo(lastGroupSet).ShouldBe(0);
    }
}
