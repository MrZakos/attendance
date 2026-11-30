using Attendance.Domain.Identity;

namespace Attendance.Application.Tenancy;

public interface ITenantContext
{
    TenantId? TenantId { get; }
}
