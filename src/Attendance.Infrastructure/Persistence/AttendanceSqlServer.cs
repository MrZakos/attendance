using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Persistence;

public static class AttendanceSqlServer
{
    public const int CompatibilityLevel = 160;
    private const string MessageLanguage = "us_english";
    private const int MaxRetryCount = 3;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(5);

    public static TBuilder UseAttendanceSqlServer<TBuilder>(this TBuilder options, string connectionString, string? migrationsHistoryTable = null)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(options);

        var connection = new SqlConnectionStringBuilder(connectionString)
        {
            ConnectRetryCount = 0,
            CurrentLanguage = MessageLanguage,
        };
        options.UseSqlServer(connection.ConnectionString, sqlServer =>
        {
            sqlServer
                .UseCompatibilityLevel(CompatibilityLevel)
                .ExecutionStrategy(dependencies => new AttendanceExecutionStrategy(dependencies, MaxRetryCount, MaxRetryDelay));
            if (migrationsHistoryTable is not null)
            {
                sqlServer.MigrationsHistoryTable(migrationsHistoryTable);
            }
        });
        return options;
    }
}
