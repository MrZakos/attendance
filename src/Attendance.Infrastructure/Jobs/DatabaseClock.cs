using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Jobs;

internal static class DatabaseClock
{
    public static async Task<DateTimeOffset> NowAsync(DbContext db, CancellationToken cancellationToken)
    {
        var now = await db.Database.SqlQuery<DateTime>($"SELECT SYSUTCDATETIME() AS [Value]").SingleAsync(cancellationToken);
        return new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc));
    }
}
