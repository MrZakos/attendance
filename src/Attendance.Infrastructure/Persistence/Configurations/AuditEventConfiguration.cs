using Attendance.Domain.Audit;
using Attendance.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("AuditEvents", table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint("CK_AuditEvents_Data", "ISJSON([Data]) = 1");
        });

        builder.HasKey(auditEvent => new { auditEvent.TenantId, auditEvent.Id });
        builder.Property(auditEvent => auditEvent.TenantId);
        builder.Property(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.At);
        builder.Property(auditEvent => auditEvent.Actor).HasMaxLength(100);
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(100).IsUnicode(false);
        builder.Property(auditEvent => auditEvent.Entity).HasMaxLength(200);
        builder.Property(auditEvent => auditEvent.Data);
        builder.Property(auditEvent => auditEvent.CorrelationId).HasMaxLength(100).IsUnicode(false);

        builder.HasIndex(auditEvent => new { auditEvent.TenantId, auditEvent.At }).HasDatabaseName("IX_AuditEvents_At");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(auditEvent => auditEvent.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
