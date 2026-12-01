using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Attendance.Infrastructure.Persistence;

internal sealed class AttendanceExecutionStrategy(ExecutionStrategyDependencies dependencies, int maxRetryCount, TimeSpan maxRetryDelay)
    : SqlServerRetryingExecutionStrategy(dependencies, maxRetryCount, maxRetryDelay, errorNumbersToAdd: null)
{
    private const byte FirstFatalSeverity = 20;
    private const string SqlClientSource = "Microsoft.Data.SqlClient";
    private const string ConnectionGoneBetweenCommands = "requires an open and available Connection";

    internal static bool IsLostConnection(Exception exception) =>
        exception is SqlException { Class: >= FirstFatalSeverity }
        || (exception is InvalidOperationException { Source: SqlClientSource } invalid
            && invalid.Message.Contains(ConnectionGoneBetweenCommands, StringComparison.Ordinal));

    protected override bool ShouldRetryOn(Exception exception) => base.ShouldRetryOn(exception) || IsLostConnection(exception);
}
