using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Identity;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Clocking;

internal sealed class EfClockingStore(AttendanceDbContext db, IIdGenerator ids, TimeProvider clock) : IClockingStore
{
    private static readonly Func<AttendanceDbContext, TenantId, UserId, CancellationToken, Task<EmployeeStanding?>> EmployeeOf =
        EF.CompileAsyncQuery((AttendanceDbContext context, TenantId company, UserId user, CancellationToken token) =>
            context.Employees
                .Where(employee => employee.TenantId == company && employee.UserId == user)
                .Select(employee => new EmployeeStanding(employee.Id, employee.Status == EmployeeStatus.Active))
                .SingleOrDefault());

    private static readonly Func<AttendanceDbContext, TenantId, EmployeeId, CancellationToken, Task<Shift?>> OpenShiftOf =
        EF.CompileAsyncQuery((AttendanceDbContext context, TenantId company, EmployeeId employee, CancellationToken token) =>
            context.Shifts.SingleOrDefault(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status == ShiftStatus.Open));

    private static readonly Func<AttendanceDbContext, TenantId, EmployeeId, CancellationToken, Task<Shift?>> LatestShiftOf =
        EF.CompileAsyncQuery((AttendanceDbContext context, TenantId company, EmployeeId employee, CancellationToken token) =>
            context.Shifts
                .Where(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status != ShiftStatus.Voided)
                .OrderByDescending(shift => shift.Start.Moment)
                .FirstOrDefault());

    public async Task<ClockingState?> ForClockInAsync(TenantId company, UserId user, CancellationToken cancellationToken) =>
        await EmployeeOf(db, company, user, cancellationToken) is { } standing
            ? new ClockingState(standing.Employee, standing.CanClock, standing.CanClock ? await OpenShiftOf(db, company, standing.Employee, cancellationToken) : null)
            : null;

    public async Task<ClockingState?> ForClockOutAsync(TenantId company, UserId user, CancellationToken cancellationToken)
    {
        if (await EmployeeOf(db, company, user, cancellationToken) is not { } standing)
        {
            return null;
        }

        var shift = standing.CanClock
            ? await OpenShiftOf(db, company, standing.Employee, cancellationToken) ?? await LatestShiftOf(db, company, standing.Employee, cancellationToken)
            : null;
        return new ClockingState(standing.Employee, standing.CanClock, shift);
    }

    public void Add(Shift shift) => db.Shifts.Add(shift);

    public void Add(ClockEvent clockEvent) => db.ClockEvents.Add(clockEvent);

    public void Record(TenantId company, AuditEntry entry) => db.AuditEvents.Add(AuditRecords.Company(company, entry, ids, clock));
}
