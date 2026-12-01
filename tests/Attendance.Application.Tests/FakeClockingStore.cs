using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Tests;

internal sealed class FakeClockingStore : IClockingStore
{
    public ClockingState? State { get; set; }

    public List<Shift> Shifts { get; } = [];

    public List<ClockEvent> Events { get; } = [];

    public List<AuditEntry> Audit { get; } = [];

    public Task<ClockingState?> ForClockInAsync(TenantId company, UserId user, CancellationToken cancellationToken) => Task.FromResult(State);

    public Task<ClockingState?> ForClockOutAsync(TenantId company, UserId user, CancellationToken cancellationToken) => Task.FromResult(State);

    public void Add(Shift shift) => Shifts.Add(shift);

    public void Add(ClockEvent clockEvent) => Events.Add(clockEvent);

    public void Record(TenantId company, AuditEntry entry) => Audit.Add(entry);
}
