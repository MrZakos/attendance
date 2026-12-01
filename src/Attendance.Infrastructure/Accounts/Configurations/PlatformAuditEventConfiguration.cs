using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Accounts.Configurations;

internal sealed class PlatformAuditEventConfiguration : IEntityTypeConfiguration<PlatformAuditEvent>
{
    public void Configure(EntityTypeBuilder<PlatformAuditEvent> builder)
    {
        builder.ToTable("PlatformAuditEvents", table => table.HasCheckConstraint("CK_PlatformAuditEvents_Data", "ISJSON([Data]) = 1"));
        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.Id).ValueGeneratedNever();
        builder.Property(auditEvent => auditEvent.At).HasPrecision(7);
        builder.Property(auditEvent => auditEvent.Actor).HasMaxLength(100);
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(100).IsUnicode(false);
        builder.Property(auditEvent => auditEvent.Entity).HasMaxLength(200);
        builder.Property(auditEvent => auditEvent.CorrelationId).HasMaxLength(100).IsUnicode(false);
        builder.HasIndex(auditEvent => auditEvent.At).HasDatabaseName("IX_PlatformAuditEvents_At");
    }
}
