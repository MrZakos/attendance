using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking;

public interface IAttendanceReads
{
    Task<EmployeeStanding?> EmployeeAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<ShiftView?> OpenShiftAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken);

    Task<IReadOnlyList<ShiftView>> FlaggedShiftsAsync(TenantId company, EmployeeId employee, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<ShiftView>> ShiftsAsync(TenantId company, EmployeeId employee, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken);
}
