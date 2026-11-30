using Attendance.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Attendance.Infrastructure.Persistence;

public sealed class TenantDbContextFactory
{
    private readonly PooledDbContextFactory<AttendanceDbContext> _pool;

    internal TenantDbContextFactory(DbContextOptions<AttendanceDbContext> options) =>
        _pool = new PooledDbContextFactory<AttendanceDbContext>(options);

    public AttendanceDbContext CreateFor(TenantId tenantId)
    {
        var context = _pool.CreateDbContext();
        context.TenantId = tenantId;
        return context;
    }
}
