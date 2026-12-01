using Attendance.Domain.Employees;
using Attendance.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class ClockEventConfiguration : IEntityTypeConfiguration<ClockEvent>
{
    public void Configure(EntityTypeBuilder<ClockEvent> builder)
    {
        builder.ToTable("ClockEvents", table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint("CK_ClockEvents_ProviderResponse", "ISJSON([ProviderResponse]) = 1");
            table.HasCheckConstraint("CK_ClockEvents_RoundTrip", "[RoundTripTicks] >= 0");
        });

        builder.HasKey(clockEvent => new { clockEvent.TenantId, clockEvent.Id });
        builder.Property(clockEvent => clockEvent.TenantId);
        builder.Property(clockEvent => clockEvent.Id);
        builder.Property(clockEvent => clockEvent.EmployeeId);
        builder.Property(clockEvent => clockEvent.ShiftId);
        builder.Property(clockEvent => clockEvent.Kind);
        builder.Property(clockEvent => clockEvent.OccurredAt);
        builder.Property(clockEvent => clockEvent.TimeZoneId).HasMaxLength(64).IsUnicode(false);
        builder.Property(clockEvent => clockEvent.Provider).HasMaxLength(50).IsUnicode(false);
        builder.Property(clockEvent => clockEvent.RoundTrip).HasColumnName("RoundTripTicks");
        builder.Property(clockEvent => clockEvent.ServerSkew).HasColumnName("ServerSkewTicks");
        builder.Property(clockEvent => clockEvent.ProviderResponse);
        builder.Property(clockEvent => clockEvent.IdempotencyKey);

        builder.HasIndex(clockEvent => new { clockEvent.TenantId, clockEvent.ShiftId, clockEvent.Kind })
            .IsUnique()
            .HasDatabaseName("UX_ClockEvents_OnePunchOfEachKindPerShift");
        builder.HasIndex(clockEvent => new { clockEvent.TenantId, clockEvent.EmployeeId, clockEvent.OccurredAt })
            .HasDatabaseName("IX_ClockEvents_EmployeeOccurredAt");
        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(clockEvent => new { clockEvent.TenantId, clockEvent.ShiftId })
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(clockEvent => new { clockEvent.TenantId, clockEvent.EmployeeId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
