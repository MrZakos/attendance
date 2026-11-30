using Attendance.Domain.Identity;

namespace Attendance.Application.Tenancy;

public sealed class TenantContext : ITenantContext
{
    public TenantId? TenantId { get; private set; }

    public void Set(TenantId tenantId)
    {
        if (TenantId is { } current && current != tenantId)
        {
            throw new InvalidOperationException("The company of a request cannot change once it is set.");
        }

        TenantId = tenantId;
    }
}
