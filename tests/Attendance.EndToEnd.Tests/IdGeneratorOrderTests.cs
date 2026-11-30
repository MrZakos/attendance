using System.Data;
using System.Text.Json;
using Attendance.Application.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class IdGeneratorOrderTests(AppHostFixture fixture)
{
    [Fact]
    public async Task GeneratedIdsSortInSqlServerInTheOrderTheyWereMade()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var generator = fixture.AppServices.GetRequiredService<IIdGenerator>();
        var made = Enumerable.Range(0, 500).Select(_ => generator.NewId()).ToList();

        var sorted = await fixture.QueryAsync(
            "SELECT CAST([value] AS uniqueidentifier) FROM OPENJSON(@ids) ORDER BY CAST([value] AS uniqueidentifier);",
            cancellationToken,
            new SqlParameter("@ids", SqlDbType.NVarChar, -1) { Value = JsonSerializer.Serialize(made) });

        sorted.Select(row => (Guid)row[0]).ShouldBe(made);
    }
}
