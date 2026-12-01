using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Accounts.Configurations;

internal sealed class ActivationCodeConfiguration : IEntityTypeConfiguration<ActivationCode>
{
    private const int Sha256HexLength = 64;
    private const int MillisecondPrecision = 3;

    public void Configure(EntityTypeBuilder<ActivationCode> builder)
    {
        builder.ToTable("ActivationCodes");
        builder.HasKey(code => code.Id);
        builder.Property(code => code.Id).ValueGeneratedNever();
        builder.Property(code => code.CodeHash).HasMaxLength(Sha256HexLength).IsFixedLength().IsUnicode(false);
        builder.Property(code => code.CreatedAtUtc).HasPrecision(MillisecondPrecision);
        builder.Property(code => code.ExpiresAtUtc).HasPrecision(MillisecondPrecision);
        builder.Property(code => code.UsedAtUtc).HasPrecision(MillisecondPrecision);
        builder.Property(code => code.RevokedAtUtc).HasPrecision(MillisecondPrecision);
        builder.HasIndex(code => code.UserId)
            .IsUnique()
            .HasFilter("[UsedAtUtc] IS NULL AND [RevokedAtUtc] IS NULL")
            .HasDatabaseName("UX_ActivationCodes_OneLivePerUser");
        builder.HasOne<AttendanceUser>().WithMany().HasForeignKey(code => code.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
