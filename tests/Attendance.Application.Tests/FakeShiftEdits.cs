using Attendance.Application.Audit;
using Attendance.Application.Corrections;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Tests;

internal sealed class FakeShiftEdits : IShiftEdits
{
    public List<Shift> Shifts { get; } = [];

    public List<ShiftCorrection> Corrections { get; } = [];

    public List<AuditEntry> Audit { get; } = [];

    public List<EmployeeId> Locks { get; } = [];

    public Exception? Failure { get; set; }

    public bool LoseFirstAcknowledgement { get; set; }

    public async Task<TResult> UnderEmployeeLockAsync<TResult>(
        TenantId company,
        EmployeeId employee,
        Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken)
    {
        Locks.Add(employee);
        if (Failure is { } failure)
        {
            throw failure;
        }

        if (LoseFirstAcknowledgement)
        {
            LoseFirstAcknowledgement = false;
            await work(cancellationToken);
        }

        return await work(cancellationToken);
    }

    public Task<Shift?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        Task.FromResult(Shifts.Find(candidate => candidate.TenantId == company && candidate.Id == shift));

    public Task<bool> OverlapsAsync(
        TenantId company,
        EmployeeId employee,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt,
        ShiftId? except,
        CancellationToken cancellationToken) =>
        Task.FromResult(Shifts.Exists(shift => shift.TenantId == company
            && shift.EmployeeId == employee
            && shift.Status != ShiftStatus.Voided
            && shift.Id != except
            && (endsAt is null || shift.Start.Moment < endsAt)
            && (shift.Status == ShiftStatus.Open
                || (shift.Status == ShiftStatus.MissingClockOut && shift.Start.Moment >= startsAt)
                || (shift.Status == ShiftStatus.Closed && shift.End!.Moment > startsAt))));

    public void Add(Shift shift) => Shifts.Add(shift);

    public void Add(ShiftCorrection correction) => Corrections.Add(correction);

    public void Record(TenantId company, AuditEntry entry) => Audit.Add(entry);
}
