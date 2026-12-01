using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;

namespace Attendance.Infrastructure.Tests;

public sealed class AttendanceExecutionStrategyTests
{
    private const string Unopened = "Server=127.0.0.1,1;Database=none;Integrated Security=false;TrustServerCertificate=true;Connect Timeout=1";

    [Fact]
    public async Task ACommandOnAConnectionThatIsNotOpenIsRetried()
    {
        await using var connection = new SqlConnection(Unopened);
        await using var command = new SqlCommand("SELECT 1;", connection);

        var lost = await Should.ThrowAsync<InvalidOperationException>(() => command.ExecuteReaderAsync(TestContext.Current.CancellationToken));

        AttendanceExecutionStrategy.IsLostConnection(lost).ShouldBeTrue(lost.Message);
    }

    [Fact]
    public void ATransactionOnAConnectionThatIsNotOpenIsRetried()
    {
        using var connection = new SqlConnection(Unopened);

        var lost = Should.Throw<InvalidOperationException>(() => connection.BeginTransaction());

        AttendanceExecutionStrategy.IsLostConnection(lost).ShouldBeTrue(lost.Message);
    }

    [Fact]
    public void AnInvalidOperationThatIsNotAboutTheConnectionIsNotRetried()
    {
        var missing = Should.Throw<InvalidOperationException>(() => Array.Empty<int>().Single());

        AttendanceExecutionStrategy.IsLostConnection(missing).ShouldBeFalse(missing.Message);
    }
}
