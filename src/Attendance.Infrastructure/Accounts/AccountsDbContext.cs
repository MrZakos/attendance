using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Accounts;

public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options)
    : IdentityDbContext<
        AttendanceUser,
        AttendanceRole,
        Guid,
        IdentityUserClaim<Guid>,
        IdentityUserRole<Guid>,
        IdentityUserLogin<Guid>,
        IdentityRoleClaim<Guid>,
        IdentityUserToken<Guid>,
        IdentityUserPasskey<Guid>>(options),
    IDataProtectionKeyContext
{
    public const string MigrationsHistoryTable = "__AccountsMigrationsHistory";
    private static readonly string ConfigurationNamespace = typeof(AccountsDbContext).Namespace + ".Configurations";

    public DbSet<ActivationCode> ActivationCodes => Set<ActivationCode>();

    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<PlatformAuditEvent> PlatformAuditEvents => Set<PlatformAuditEvent>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(
            typeof(AccountsDbContext).Assembly,
            type => string.Equals(type.Namespace, ConfigurationNamespace, StringComparison.Ordinal));
    }
}
