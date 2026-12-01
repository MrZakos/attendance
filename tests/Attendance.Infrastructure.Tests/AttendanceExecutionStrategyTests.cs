using Attendance.Infrastructure.Persistence;

namespace Attendance.Infrastructure.Tests;

public sealed class AttendanceExecutionStrategyTests
{
    private const string SqlClient = "Microsoft.Data.SqlClient";
    private const string BrokenBetweenCommands =
        "BeginExecuteReader requires an open and available Connection. The connection's current state is open.";

    [Fact]
    public void AConnectionThatBrokeBetweenCommandsIsRetried() =>
        AttendanceExecutionStrategy.IsLostConnection(new InvalidOperationException(BrokenBetweenCommands) { Source = SqlClient }).ShouldBeTrue();

    [Fact]
    public void OtherInvalidOperationsOfSqlClientAreNotRetried() =>
        AttendanceExecutionStrategy.IsLostConnection(
                new InvalidOperationException("There is already an open DataReader associated with this Connection which must be closed first.") { Source = SqlClient })
            .ShouldBeFalse();

    [Fact]
    public void TheSameMessageFromElsewhereIsNotRetried() =>
        AttendanceExecutionStrategy.IsLostConnection(new InvalidOperationException(BrokenBetweenCommands) { Source = "Attendance.Infrastructure" }).ShouldBeFalse();
}
