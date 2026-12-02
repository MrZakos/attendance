using Attendance.Application.Clocking;
using Attendance.Domain.Employees;
using Attendance.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public const string OneOpenShiftPerEmployee = ClockingConstraints.OneOpenShiftPerEmployee;

    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("Shifts", table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint("CK_Shifts_Status", $"[Status] BETWEEN {(byte)ShiftStatus.Open} AND {(byte)ShiftStatus.Voided}");
            table.HasCheckConstraint(
                "CK_Shifts_EndComplete",
                "([EndAt] IS NULL AND [EndSource] IS NULL AND [EndOrigin] IS NULL) OR ([EndAt] IS NOT NULL AND [EndSource] IS NOT NULL AND [EndOrigin] IS NOT NULL)");
            table.HasCheckConstraint("CK_Shifts_EndAfterStart", "[EndAt] IS NULL OR [EndAt] > [StartAt]");
            table.HasCheckConstraint(
                "CK_Shifts_DurationMatchesTimes",
                "([EndAt] IS NULL AND [DurationTicks] IS NULL) OR ([EndAt] IS NOT NULL AND [DurationTicks] IS NOT NULL AND [DurationTicks] = DATEDIFF_BIG(nanosecond, [StartAt], [EndAt]) / 100)");
            table.HasCheckConstraint("CK_Shifts_OpenHasNoEnd", $"[Status] <> {(byte)ShiftStatus.Open} OR [EndAt] IS NULL");
            table.HasCheckConstraint("CK_Shifts_ClosedHasEnd", $"[Status] <> {(byte)ShiftStatus.Closed} OR [EndAt] IS NOT NULL");
        });

        builder.HasKey(shift => new { shift.TenantId, shift.Id });
        builder.Property(shift => shift.TenantId);
        builder.Property(shift => shift.Id);
        builder.Property(shift => shift.EmployeeId);
        builder.Property(shift => shift.WorkDate);
        builder.Property(shift => shift.Status);
        builder.Property(shift => shift.Duration).HasColumnName("DurationTicks");
        builder.Property(shift => shift.IsManual);
        builder.Property(shift => shift.IsCorrected);
        builder.Property(shift => shift.Revision);
        builder.ComplexProperty(shift => shift.Start, start => ClockTimeColumns.Map(start, "Start"));
        builder.ComplexProperty(shift => shift.End, end => ClockTimeColumns.Map(end, "End"));
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        builder.HasIndex(shift => new { shift.TenantId, shift.EmployeeId })
            .IsUnique()
            .HasFilter($"[Status] = {(byte)ShiftStatus.Open}")
            .HasDatabaseName(OneOpenShiftPerEmployee);
        builder.HasIndex(shift => new { shift.TenantId, shift.EmployeeId, shift.WorkDate })
            .HasDatabaseName("IX_Shifts_EmployeeWorkDate");
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(shift => new { shift.TenantId, shift.EmployeeId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
