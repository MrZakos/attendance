using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Accounts.Configurations;

internal sealed class AttendanceUserConfiguration : IEntityTypeConfiguration<AttendanceUser>
{
    public void Configure(EntityTypeBuilder<AttendanceUser> builder)
    {
        builder.Property(user => user.DisplayName).HasMaxLength(200);
        builder.Property(user => user.TenantId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.HasIndex(user => user.TenantId).HasDatabaseName("IX_AspNetUsers_TenantId");
    }
}
