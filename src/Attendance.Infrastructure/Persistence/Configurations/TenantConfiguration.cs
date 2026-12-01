using Attendance.Domain.Accounts;
using Attendance.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    private const int CodeMaxLength = 30;

    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable(TenantTables.CompaniesTable, table =>
        {
            table.HasCheckConstraint("CK_Tenants_Id", "[Id] <> '00000000-0000-0000-0000-000000000000'");
            table.HasCheckConstraint("CK_Tenants_MissingClockOutLimit", "[MissingClockOutLimitTicks] > 0");
            table.HasCheckConstraint("CK_Tenants_RetentionYears", $"[RetentionYears] >= {TenantSettings.MinimumRetentionYears}");
            table.HasCheckConstraint(
                "CK_Tenants_Code",
                $"LEN([Code]) >= 2 AND LEFT([Code], 1) <> '-' AND [Code] COLLATE Latin1_General_BIN2 NOT LIKE '%[^a-z0-9-]%' AND [Code] <> '{SignInName.PlatformCompanyCode}'");
        });

        builder.HasKey(tenant => tenant.Id);
        builder.Property(tenant => tenant.Id).ValueGeneratedNever();
        builder.Property(tenant => tenant.Name).HasMaxLength(200);
        builder.Property(tenant => tenant.Code).HasMaxLength(CodeMaxLength).IsUnicode(false);
        builder.Property(tenant => tenant.TimeZoneId).HasMaxLength(64).IsUnicode(false);
        builder.Property(tenant => tenant.Status);
        builder.ComplexProperty(tenant => tenant.Settings, settings =>
        {
            settings.Property(value => value.MissingClockOutLimit).HasColumnName("MissingClockOutLimitTicks");
            settings.Property(value => value.RetentionYears).HasColumnName("RetentionYears");
            settings.Property(value => value.RequireEmployeeMfa).HasColumnName("RequireEmployeeMfa");
        });
        builder.Ignore(tenant => tenant.TimeZone);
        builder.Ignore(tenant => tenant.IsActive);
        builder.Property<byte[]>("RowVersion").IsRowVersion();
        builder.HasIndex(tenant => tenant.Code).IsUnique().HasDatabaseName("UX_Tenants_Code");
    }
}
