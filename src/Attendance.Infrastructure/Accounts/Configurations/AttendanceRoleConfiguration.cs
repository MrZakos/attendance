using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Accounts.Configurations;

internal sealed class AttendanceRoleConfiguration : IEntityTypeConfiguration<AttendanceRole>
{
    public void Configure(EntityTypeBuilder<AttendanceRole> builder) =>
        builder.HasData(AccountRoles.Ids.Select(role => new AttendanceRole
        {
            Id = role.Value,
            Name = role.Key,
            NormalizedName = role.Key.ToUpperInvariant(),
            ConcurrencyStamp = role.Value.ToString("N", CultureInfo.InvariantCulture),
        }));
}
