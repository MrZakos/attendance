using Attendance.Application.Clocking;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Clocking;

internal sealed class EfAttendanceReads(AttendanceDbContext db) : IAttendanceReads
{
    public Task<EmployeeStanding?> EmployeeAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        db.Employees.AsNoTracking()
            .Where(employee => employee.TenantId == company && employee.UserId == user)
            .Select(employee => new EmployeeStanding(employee.Id, employee.Status == EmployeeStatus.Active))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ShiftView?> OpenShiftAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await db.Shifts.AsNoTracking()
            .SingleOrDefaultAsync(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status == ShiftStatus.Open, cancellationToken) is { } open
            ? ShiftView.From(open)
            : null;

    public async Task<IReadOnlyList<ShiftView>> FlaggedShiftsAsync(TenantId company, EmployeeId employee, int limit, CancellationToken cancellationToken) =>
        [.. (await db.Shifts.AsNoTracking()
            .Where(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status == ShiftStatus.MissingClockOut)
            .OrderByDescending(shift => shift.Start.Moment)
            .Take(limit)
            .ToListAsync(cancellationToken)).Select(ShiftView.From)];

    public async Task<IReadOnlyList<ShiftView>> ShiftsAsync(TenantId company, EmployeeId employee, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken) =>
        [.. (await db.Shifts.AsNoTracking()
            .Where(shift => shift.TenantId == company
                && shift.EmployeeId == employee
                && shift.Status != ShiftStatus.Voided
                && shift.WorkDate >= firstDay
                && shift.WorkDate <= lastDay)
            .ToListAsync(cancellationToken)).Select(ShiftView.From)];
}
