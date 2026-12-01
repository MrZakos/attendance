using Attendance.Application.Clocking;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Tests;

internal sealed class FakeAttendanceReads : IAttendanceReads
{
    public EmployeeStanding? Standing { get; set; }

    public List<ShiftView> Shifts { get; } = [];

    public Task<EmployeeStanding?> EmployeeAsync(TenantId company, UserId user, CancellationToken cancellationToken) => Task.FromResult(Standing);

    public Task<ShiftView?> OpenShiftAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult(Shifts.FirstOrDefault(shift => shift.Status == ShiftStatus.Open));

    public Task<IReadOnlyList<ShiftView>> FlaggedShiftsAsync(TenantId company, EmployeeId employee, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ShiftView>>([.. Shifts.Where(shift => shift.Status == ShiftStatus.MissingClockOut).Take(limit)]);

    public Task<IReadOnlyList<ShiftView>> ShiftsAsync(TenantId company, EmployeeId employee, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ShiftView>>([.. Shifts.Where(shift => shift.WorkDate >= firstDay && shift.WorkDate <= lastDay)]);
}
