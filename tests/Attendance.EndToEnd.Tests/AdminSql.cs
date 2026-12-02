using System.Data;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

internal static class AdminSql
{
    public const int PermissionDenied = 229;
    public const int ColumnPermissionDenied = 230;
    public const int CreateTablePermissionDenied = 262;
    public const int ConstraintViolation = 547;
    public const int BlockPredicateViolation = 33504;

    public static async Task<int> ExecuteAsync(this AppHostFixture fixture, string sql, CancellationToken cancellationToken, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<DateTimeOffset> LatestSessionIssuedAtAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken)
    {
        var expires = (await fixture.QueryAsync(
            "SELECT MAX(s.[ExpiresAtUtc]) FROM [AuthSessions] s JOIN [AspNetUsers] u ON u.[Id] = s.[UserId] WHERE u.[UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", signInName)))[0][0];
        return new DateTimeOffset(DateTime.SpecifyKind((DateTime)expires, DateTimeKind.Utc)) - AppHostFixture.SessionIdleTimeout;
    }

    public static async Task<List<object[]>> QueryAsync(this AppHostFixture fixture, string sql, CancellationToken cancellationToken, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = Command(connection, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<object[]>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(values);
        }

        return rows;
    }

    public static async Task KillSessionAsync(this AppHostFixture fixture, SqlSession session, CancellationToken cancellationToken)
    {
        await fixture.ExecuteAsync(
            "DECLARE @kill nvarchar(30) = N'KILL ' + CAST(@session AS nvarchar(10)); EXEC (@kill);",
            cancellationToken,
            new SqlParameter("@session", session.Id));

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var remaining = await fixture.QueryAsync(
                "SELECT 1 FROM sys.dm_exec_sessions WHERE [session_id] = @session AND [login_time] = @loginTime;",
                cancellationToken,
                new SqlParameter("@session", session.Id),
                new SqlParameter("@loginTime", SqlDbType.DateTime) { Value = session.LoginTime });
            if (remaining.Count == 0)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        throw new InvalidOperationException($"Session {session.Id} is still alive after KILL.");
    }

    private static SqlCommand Command(SqlConnection connection, string sql, SqlParameter[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);
        return command;
    }
}
