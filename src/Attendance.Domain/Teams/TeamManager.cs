using Attendance.Domain.Identity;

namespace Attendance.Domain.Teams;

public sealed class TeamManager(TenantId tenantId, TeamId teamId, EmployeeId employeeId)
{
    public TenantId TenantId { get; } = tenantId;

    public TeamId TeamId { get; } = teamId;

    public EmployeeId EmployeeId { get; } = employeeId;
}
