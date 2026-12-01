using Attendance.Application.Audit;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeAuditLog : IAuditLog
{
    public List<(TenantId Company, AuditEntry Entry)> CompanyEntries { get; } = [];

    public List<AuditEntry> PlatformEntries { get; } = [];

    public Task WriteAsync(TenantId company, AuditEntry entry, CancellationToken cancellationToken)
    {
        CompanyEntries.Add((company, entry));
        return Task.CompletedTask;
    }

    public Task WritePlatformAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        PlatformEntries.Add(entry);
        return Task.CompletedTask;
    }
}
