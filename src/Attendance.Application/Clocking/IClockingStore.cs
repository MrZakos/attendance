using Attendance.Application.Audit;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking;

public interface IClockingStore
{
    Task<ClockingState?> ForClockInAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    Task<ClockingState?> ForClockOutAsync(TenantId company, UserId user, CancellationToken cancellationToken);

    void Add(Shift shift);

    void Add(ClockEvent clockEvent);

    void Record(TenantId company, AuditEntry entry);
}
