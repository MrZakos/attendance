using System.Globalization;
using Attendance.Application.Audit;
using Attendance.Application.Corrections;
using Attendance.Application.Identity;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Corrections;

internal sealed class EfShiftEdits(AttendanceDbContext db, IIdGenerator ids, TimeProvider clock) : IShiftEdits
{
    public Task<TResult> UnderEmployeeLockAsync<TResult>(
        TenantId company,
        EmployeeId employee,
        Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        return db.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                await TakeEmployeeLockAsync(company, employee, token);
                var result = await work(token);
                await transaction.CommitAsync(CancellationToken.None);
                return result;
            },
            cancellationToken);
    }

    public Task<Shift?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        db.Shifts.SingleOrDefaultAsync(candidate => candidate.TenantId == company && candidate.Id == shift, cancellationToken);

    public Task<bool> OverlapsAsync(
        TenantId company,
        EmployeeId employee,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt,
        ShiftId? except,
        CancellationToken cancellationToken)
    {
        var others = db.Shifts.Where(shift => shift.TenantId == company && shift.EmployeeId == employee && shift.Status != ShiftStatus.Voided);
        if (except is { } excluded)
        {
            others = others.Where(shift => shift.Id != excluded);
        }

        if (endsAt is { } until)
        {
            others = others.Where(shift => shift.Start.Moment < until);
        }

        return others.AnyAsync(
            shift => shift.Status == ShiftStatus.Open
                || (shift.Status == ShiftStatus.MissingClockOut && shift.Start.Moment >= startsAt)
                || (shift.Status == ShiftStatus.Closed && shift.End!.Moment > startsAt),
            cancellationToken);
    }

    public void Add(Shift shift) => db.Shifts.Add(shift);

    public void Add(ShiftCorrection correction) => db.ShiftCorrections.Add(correction);

    public void Record(TenantId company, AuditEntry entry) => db.AuditEvents.Add(AuditRecords.Company(company, entry, ids, clock));

    private Task<int> TakeEmployeeLockAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken)
    {
        var resource = string.Create(CultureInfo.InvariantCulture, $"employee-shifts:{company.Value:N}:{employee.Value:N}");
        return db.Database.ExecuteSqlAsync(
            $"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'The employee shift lock was not granted.', 1;
            """,
            cancellationToken);
    }
}
