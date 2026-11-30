using System.Data.SqlTypes;
using Attendance.Infrastructure.Identity;

namespace Attendance.Infrastructure.Tests;

public sealed class SqlServerSequentialIdGeneratorTests
{
    [Fact]
    public void IdsSortInSqlServerOrderAsTheyAreMade()
    {
        var generator = new SqlServerSequentialIdGenerator();

        var ids = Enumerable.Range(0, 1000).Select(_ => generator.NewId()).ToArray();

        ids.Select(id => new SqlGuid(id)).ShouldBeInOrder(SortDirection.Ascending);
        ids.Distinct().Count().ShouldBe(ids.Length);
    }
}
