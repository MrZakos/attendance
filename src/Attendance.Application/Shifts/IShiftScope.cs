using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public interface IShiftScope
{
    Task<ShiftOwner?> EmployeeAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken);

    Task<ShiftOwner?> ShiftOwnerAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken);

    Task<bool> ManagesAsync(TenantId company, UserId manager, TeamId team, CancellationToken cancellationToken);

    Task<bool> ManagesAnyTeamAsync(TenantId company, UserId manager, CancellationToken cancellationToken);
}
