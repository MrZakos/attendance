using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Attendance.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AttendanceDbContext>
{
    private const string DesignTimeConnectionString = "Server=design-time;Database=attendance";

    public AttendanceDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AttendanceDbContext>().UseAttendanceSqlServer(DesignTimeConnectionString).Options);
}
