using Attendance.Application.Audit;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections;

public interface IShiftEdits
{
    Task<TResult> UnderEmployeeLockAsync<TResult>(
        TenantId company,
        EmployeeId employee,
        Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken);

    Task<Shift?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken);

    Task<bool> OverlapsAsync(
        TenantId company,
        EmployeeId employee,
        DateTimeOffset startsAt,
        DateTimeOffset? endsAt,
        ShiftId? except,
        CancellationToken cancellationToken);

    void Add(Shift shift);

    void Add(ShiftCorrection correction);

    void Record(TenantId company, AuditEntry entry);
}
