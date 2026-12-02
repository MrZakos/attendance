using Attendance.Domain.Employees;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees", table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint(
                "CK_Employees_PersonnelNumber",
                "[PersonnelNumber] COLLATE Latin1_General_BIN2 NOT LIKE '%[^._/A-Za-z0-9-]%' AND [PersonnelNumber] COLLATE Latin1_General_BIN2 LIKE '%[A-Za-z0-9]%'");
        });

        builder.HasKey(employee => new { employee.TenantId, employee.Id });
        builder.Property(employee => employee.TenantId);
        builder.Property(employee => employee.Id);
        builder.Property(employee => employee.UserId);
        builder.Property(employee => employee.PersonnelNumber).HasMaxLength(50);
        builder.Property(employee => employee.Status);
        builder.Property(employee => employee.TeamId);
        builder.Ignore(employee => employee.CanClock);
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        builder.HasIndex(employee => new { employee.TenantId, employee.PersonnelNumber })
            .IsUnique()
            .HasDatabaseName("UX_Employees_PersonnelNumber");
        builder.HasIndex(employee => new { employee.TenantId, employee.UserId })
            .IsUnique()
            .IncludeProperties(employee => employee.Status)
            .HasDatabaseName("UX_Employees_UserId");
        builder.HasIndex(employee => new { employee.TenantId, employee.TeamId }).HasDatabaseName("IX_Employees_Team");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(employee => employee.TenantId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Team>()
            .WithMany()
            .HasForeignKey(employee => new { employee.TenantId, employee.TeamId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
