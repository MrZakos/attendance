using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Identity;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Clocking;
using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Attendance.Infrastructure.Companies;

internal sealed class CompanyRegistry(TenantDbContextFactory contexts, IIdGenerator ids, TimeProvider clock, HybridCache cache) : ICompanyRegistry
{
    private const string RowVersion = "RowVersion";
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int DuplicateKeyInUniqueConstraint = 2627;

    public async Task<bool> TryAddAsync(Tenant company, AuditEntry audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        await using var context = contexts.CreateFor(company.Id);
        context.Tenants.Add(company);
        context.AuditEvents.Add(AuditRecords.Company(company.Id, audit, ids, clock));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException
        {
            Number: DuplicateKeyInUniqueIndex or DuplicateKeyInUniqueConstraint,
        })
        {
            return false;
        }
    }

    public async Task<CompanyRecord?> FindAsync(TenantId company, CancellationToken cancellationToken)
    {
        await using var context = contexts.CreateFor(company);
        var found = await context.Tenants.AsNoTracking()
            .Select(tenant => new { Tenant = tenant, Version = EF.Property<byte[]>(tenant, RowVersion) })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : new CompanyRecord(found.Tenant, Convert.ToBase64String(found.Version));
    }

    public async Task<CompanyChangeResult> ChangeAsync(
        TenantId company,
        string? expectedVersion,
        Func<Tenant, AuditEntry> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        await using var context = contexts.CreateFor(company);
        var tenant = await context.Tenants.SingleOrDefaultAsync(cancellationToken);
        if (tenant is null)
        {
            return new CompanyMissing();
        }

        var version = context.Entry(tenant).Property<byte[]>(RowVersion);
        if (expectedVersion is not null)
        {
            if (!TryDecode(expectedVersion, out var expected))
            {
                return new CompanyChangeStale();
            }

            version.OriginalValue = expected;
        }

        context.AuditEvents.Add(AuditRecords.Company(company, change(tenant), ids, clock));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CompanyChangeStale();
        }

        await cache.RemoveAsync(CachedClockSettings.Key(company), CancellationToken.None);

        return new CompanyChangeSaved(new CompanyRecord(tenant, Convert.ToBase64String(version.CurrentValue)));
    }

    private static bool TryDecode(string version, out byte[] bytes)
    {
        bytes = new byte[version.Length];
        if (Convert.TryFromBase64String(version, bytes, out var written))
        {
            bytes = bytes[..written];
            return true;
        }

        return false;
    }
}
