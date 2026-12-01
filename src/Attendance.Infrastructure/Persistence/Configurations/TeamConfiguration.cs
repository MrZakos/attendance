using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Persistence.Configurations;

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public const string UniqueName = "UX_Teams_Name";

    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("Teams", table => table.RequireTenant());

        builder.HasKey(team => new { team.TenantId, team.Id });
        builder.Property(team => team.TenantId);
        builder.Property(team => team.Id);
        builder.Property(team => team.Name).HasMaxLength(Team.LongestName);
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        builder.HasIndex(team => new { team.TenantId, team.Name }).IsUnique().HasDatabaseName(UniqueName);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(team => team.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
