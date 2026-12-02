using Attendance.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class ShiftCorrectionConfiguration : IEntityTypeConfiguration<ShiftCorrection>
{
    public void Configure(EntityTypeBuilder<ShiftCorrection> builder)
    {
        builder.ToTable("ShiftCorrections", table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint("CK_ShiftCorrections_Kind", $"[Kind] BETWEEN {(byte)ShiftCorrectionKind.Added} AND {(byte)ShiftCorrectionKind.Voided}");
            table.HasCheckConstraint("CK_ShiftCorrections_Before", "[Before] IS NULL OR ISJSON([Before]) = 1");
            table.HasCheckConstraint("CK_ShiftCorrections_After", "ISJSON([After]) = 1");
            table.HasCheckConstraint("CK_ShiftCorrections_Reason", "LEN([Reason]) > 0");
        });

        builder.HasKey(correction => new { correction.TenantId, correction.Id });
        builder.Property(correction => correction.TenantId);
        builder.Property(correction => correction.Id);
        builder.Property(correction => correction.ShiftId);
        builder.Property(correction => correction.Kind);
        builder.Property(correction => correction.Before);
        builder.Property(correction => correction.After);
        builder.Property(correction => correction.Reason).HasMaxLength(ShiftCorrection.LongestReason);
        builder.Property(correction => correction.ActorUserId);
        builder.Property(correction => correction.CreatedAtUtc);

        builder.HasIndex(correction => new { correction.TenantId, correction.ShiftId, correction.CreatedAtUtc })
            .HasDatabaseName("IX_ShiftCorrections_ShiftCreatedAt");
        builder.HasOne<Shift>()
            .WithMany()
            .HasForeignKey(correction => new { correction.TenantId, correction.ShiftId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
