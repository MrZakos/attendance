using Attendance.Domain.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal static class ClockTimeColumns
{
    public static void Map(ComplexPropertyBuilder<ClockTime> clockTime, string prefix)
    {
        clockTime.Property(time => time.Moment).HasColumnName($"{prefix}At");
        clockTime.Property(time => time.Source).HasColumnName($"{prefix}Source");
        clockTime.Property(time => time.Origin).HasColumnName($"{prefix}Origin").HasMaxLength(100);
    }
}
