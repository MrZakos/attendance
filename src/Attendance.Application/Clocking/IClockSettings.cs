using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking;

public interface IClockSettings
{
    Task<ClockSettings?> GetAsync(TenantId company, CancellationToken cancellationToken);
}
