using Attendance.Domain.Employees;
using Attendance.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class TeamManagerConfiguration : IEntityTypeConfiguration<TeamManager>
{
    public void Configure(EntityTypeBuilder<TeamManager> builder)
    {
        builder.ToTable("TeamManagers", table => table.RequireTenant());

        builder.HasKey(link => new { link.TenantId, link.TeamId, link.EmployeeId });
        builder.Property(link => link.TenantId);
        builder.Property(link => link.TeamId);
        builder.Property(link => link.EmployeeId);

        builder.HasIndex(link => new { link.TenantId, link.EmployeeId }).HasDatabaseName("IX_TeamManagers_Employee");
        builder.HasOne<Team>().WithMany().HasForeignKey(link => new { link.TenantId, link.TeamId }).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(link => new { link.TenantId, link.EmployeeId }).OnDelete(DeleteBehavior.NoAction);
    }
}
