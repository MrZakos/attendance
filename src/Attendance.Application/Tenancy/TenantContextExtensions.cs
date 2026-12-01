using Attendance.Domain.Identity;

namespace Attendance.Application.Tenancy;

public static class TenantContextExtensions
{
    public static TenantId RequiredCompany(this ITenantContext tenants)
    {
        ArgumentNullException.ThrowIfNull(tenants);

        return tenants.TenantId ?? throw new InvalidOperationException("The request has no company.");
    }
}
