using Attendance.Domain.Tenants;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Attendance.Infrastructure.Idempotency;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public const string Table = "IdempotencyKeys";
    private const int Sha256HexLength = 64;
    private const int SecondsPrecision = 3;

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable(Table, table =>
        {
            table.RequireTenant();
            table.HasCheckConstraint(
                "CK_IdempotencyKeys_CompletedHasResponse",
                $"[Status] <> {(int)IdempotencyStatus.Completed} OR ([ResponseStatusCode] IS NOT NULL AND [ResponseBody] IS NOT NULL)");
        });

        builder.HasKey(record => new { record.TenantId, record.UserId, record.Key });
        builder.Property(record => record.RequestHash).HasMaxLength(Sha256HexLength).IsFixedLength().IsUnicode(false);
        builder.Property(record => record.ClaimToken).IsConcurrencyToken();
        builder.Property(record => record.ClaimedAtUtc).HasPrecision(SecondsPrecision);
        builder.Property(record => record.ExpiresAtUtc).HasPrecision(SecondsPrecision);

        builder.HasIndex(record => new { record.TenantId, record.ExpiresAtUtc }).HasDatabaseName("IX_IdempotencyKeys_Expires");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(record => record.TenantId).OnDelete(DeleteBehavior.NoAction);
    }
}
