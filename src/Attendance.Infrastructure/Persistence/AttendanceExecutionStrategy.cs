using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Attendance.Infrastructure.Persistence;

internal sealed class AttendanceExecutionStrategy(ExecutionStrategyDependencies dependencies, int maxRetryCount, TimeSpan maxRetryDelay)
    : SqlServerRetryingExecutionStrategy(dependencies, maxRetryCount, maxRetryDelay, errorNumbersToAdd: null)
{
    private const byte FirstFatalSeverity = 20;

    private static readonly string[] LostConnectionMessages =
    [
        "requires an open and available Connection",
        "The connection is closed",
    ];

    internal static bool IsLostConnection(Exception exception) =>
        exception is SqlException { Class: >= FirstFatalSeverity }
        || (exception is InvalidOperationException
            && Array.Exists(LostConnectionMessages, message => exception.Message.Contains(message, StringComparison.Ordinal)));

    protected override bool ShouldRetryOn(Exception exception) => base.ShouldRetryOn(exception) || IsLostConnection(exception);

    protected override void OnRetry()
    {
        var database = Dependencies.CurrentContext.Context.Database;
        database.UseTransaction(null);
        var connection = database.GetDbConnection();
        if (connection.State != ConnectionState.Closed)
        {
            connection.Close();
        }
    }
}
