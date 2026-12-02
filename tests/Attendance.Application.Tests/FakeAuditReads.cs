using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeAuditReads : IAuditReads
{
    public List<AuditEntryView> Rows { get; } = [];

    public TenantId? Company { get; private set; }

    public AuditFilter? Filter { get; private set; }

    public Task<IReadOnlyList<AuditEntryView>> ListAsync(TenantId company, AuditFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        Company = company;
        Filter = filter;
        return Task.FromResult<IReadOnlyList<AuditEntryView>>([.. Rows.Take(filter.Take)]);
    }
}
