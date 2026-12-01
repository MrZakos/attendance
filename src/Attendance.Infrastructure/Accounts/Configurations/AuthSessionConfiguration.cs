using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Accounts.Configurations;

internal sealed class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    private const int MillisecondPrecision = 3;

    public void Configure(EntityTypeBuilder<AuthSession> builder)
    {
        builder.ToTable("AuthSessions");
        builder.HasKey(session => session.Key);
        builder.Property(session => session.Key).ValueGeneratedNever();
        builder.Property(session => session.SignedInAtUtc).HasPrecision(MillisecondPrecision);
        builder.Property(session => session.ExpiresAtUtc).HasPrecision(MillisecondPrecision);
        builder.HasIndex(session => session.UserId).HasDatabaseName("IX_AuthSessions_User");
        builder.HasIndex(session => session.ExpiresAtUtc).HasDatabaseName("IX_AuthSessions_Expires");
        builder.HasOne<AttendanceUser>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
