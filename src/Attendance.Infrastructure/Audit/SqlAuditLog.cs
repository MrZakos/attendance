using Attendance.Application.Audit;
using Attendance.Application.Identity;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Audit;

internal sealed class SqlAuditLog(
    TenantDbContextFactory companies,
    IDbContextFactory<AccountsDbContext> accounts,
    IIdGenerator ids,
    TimeProvider clock) : IAuditLog
{
    public async Task WriteAsync(TenantId company, AuditEntry entry, CancellationToken cancellationToken)
    {
        await using var context = companies.CreateFor(company);
        context.AuditEvents.Add(AuditRecords.Company(company, entry, ids, clock));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task WritePlatformAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        await using var context = await accounts.CreateDbContextAsync(cancellationToken);
        context.PlatformAuditEvents.Add(AuditRecords.Platform(entry, ids, clock));
        await context.SaveChangesAsync(cancellationToken);
    }
}
