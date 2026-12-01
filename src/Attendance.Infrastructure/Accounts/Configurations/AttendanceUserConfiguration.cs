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
        builder.HasIndex(user => new { user.TenantId, user.Id }).IsUnique().HasFilter(null).HasDatabaseName("UX_AspNetUsers_TenantId_Id");
    }
}
