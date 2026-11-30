using Attendance.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable(TenantTables.CompaniesTable, table =>
        {
            table.HasCheckConstraint("CK_Tenants_Id", "[Id] <> '00000000-0000-0000-0000-000000000000'");
            table.HasCheckConstraint("CK_Tenants_MissingClockOutLimit", "[MissingClockOutLimitTicks] > 0");
            table.HasCheckConstraint("CK_Tenants_RetentionYears", $"[RetentionYears] >= {TenantSettings.MinimumRetentionYears}");
        });

        builder.HasKey(tenant => tenant.Id);
        builder.Property(tenant => tenant.Id).ValueGeneratedNever();
        builder.Property(tenant => tenant.Name).HasMaxLength(200);
        builder.Property(tenant => tenant.TimeZoneId).HasMaxLength(64).IsUnicode(false);
        builder.Property(tenant => tenant.Status);
        builder.ComplexProperty(tenant => tenant.Settings, settings =>
        {
            settings.Property(value => value.MissingClockOutLimit).HasColumnName("MissingClockOutLimitTicks");
            settings.Property(value => value.RetentionYears).HasColumnName("RetentionYears");
        });
        builder.Ignore(tenant => tenant.TimeZone);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
    }
}
