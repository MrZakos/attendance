using Attendance.Domain.Audit;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;
using Attendance.Domain.Time;
using Attendance.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Persistence;

public sealed class AttendanceDbContext(DbContextOptions<AttendanceDbContext> options) : DbContext(options)
{
    public const string TenantFilter = "Tenant";
    private const string AccountsNamespace = "Attendance.Infrastructure.Accounts";

    public TenantId TenantId { get; internal set; }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamManager> TeamManagers => Set<TeamManager>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<ClockEvent> ClockEvents => Set<ClockEvent>();

    public DbSet<ShiftCorrection> ShiftCorrections => Set<ShiftCorrection>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    internal DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.AddTypedIdConversions();
        configurationBuilder.Properties<TimeSpan>().HaveConversion<long>();
        configurationBuilder.Properties<DateTimeOffset>().HavePrecision(7);
        configurationBuilder.Properties<ShiftStatus>().HaveConversion<byte>();
        configurationBuilder.Properties<EmployeeStatus>().HaveConversion<byte>();
        configurationBuilder.Properties<TenantStatus>().HaveConversion<byte>();
        configurationBuilder.Properties<ClockEventKind>().HaveConversion<byte>();
        configurationBuilder.Properties<ShiftCorrectionKind>().HaveConversion<byte>();
        configurationBuilder.Properties<ClockTimeSource>().HaveConversion<byte>();
        configurationBuilder.Properties<IdempotencyStatus>().HaveConversion<byte>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AttendanceDbContext).Assembly,
            type => type.Namespace?.StartsWith(AccountsNamespace, StringComparison.Ordinal) != true);

        modelBuilder.Entity<Tenant>().HasQueryFilter(TenantFilter, tenant => tenant.Id == TenantId);
        modelBuilder.Entity<Employee>().HasQueryFilter(TenantFilter, employee => employee.TenantId == TenantId);
        modelBuilder.Entity<Team>().HasQueryFilter(TenantFilter, team => team.TenantId == TenantId);
        modelBuilder.Entity<TeamManager>().HasQueryFilter(TenantFilter, link => link.TenantId == TenantId);
        modelBuilder.Entity<Shift>().HasQueryFilter(TenantFilter, shift => shift.TenantId == TenantId);
        modelBuilder.Entity<ClockEvent>().HasQueryFilter(TenantFilter, clockEvent => clockEvent.TenantId == TenantId);
        modelBuilder.Entity<ShiftCorrection>().HasQueryFilter(TenantFilter, correction => correction.TenantId == TenantId);
        modelBuilder.Entity<AuditEvent>().HasQueryFilter(TenantFilter, auditEvent => auditEvent.TenantId == TenantId);
        modelBuilder.Entity<IdempotencyRecord>().HasQueryFilter(TenantFilter, record => record.TenantId == TenantId);
    }
}
