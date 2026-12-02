using Attendance.Domain.Identity;

namespace Attendance.Domain.Tests;

public sealed class ComparableIdTests
{
    private static readonly Guid[] SqlServerOrder =
    [
        Guid.Parse("00000000-0000-0000-0000-000000000000"),
        Guid.Parse("01000000-0000-0000-0000-000000000000"),
        Guid.Parse("00000001-0000-0000-0000-000000000000"),
        Guid.Parse("00000000-0001-0000-0000-000000000000"),
        Guid.Parse("00000000-0000-0001-0000-000000000000"),
        Guid.Parse("00000000-0000-0000-0001-000000000000"),
        Guid.Parse("00000000-0000-0000-0100-000000000000"),
        Guid.Parse("00000000-0000-0000-0000-000000000001"),
        Guid.Parse("00000000-0000-0000-0000-010000000000"),
    ];

    [Fact]
    public void ShiftIdsSortLikeSqlServer() =>
        SqlServerOrder.Reverse().Select(value => new ShiftId(value)).Order().Select(id => id.Value).ShouldBe(SqlServerOrder);

    [Fact]
    public void AuditEventIdsSortLikeSqlServer() =>
        SqlServerOrder.Reverse().Select(value => new AuditEventId(value)).Order().Select(id => id.Value).ShouldBe(SqlServerOrder);

    [Fact]
    public void TheOperatorsAgreeWithTheOrder()
    {
        var smaller = new AuditEventId(SqlServerOrder[7]);
        var larger = new AuditEventId(SqlServerOrder[8]);

        (smaller < larger).ShouldBeTrue();
        (larger > smaller).ShouldBeTrue();
        (smaller <= new AuditEventId(SqlServerOrder[7])).ShouldBeTrue();
        (larger >= smaller).ShouldBeTrue();
        new ShiftId(SqlServerOrder[2]).CompareTo(new ShiftId(SqlServerOrder[1])).ShouldBeGreaterThan(0);
        new ShiftId(SqlServerOrder[2]).CompareTo(new ShiftId(SqlServerOrder[2])).ShouldBe(0);
    }
}
