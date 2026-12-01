using Attendance.Application.Clocking;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeClockSettings : IClockSettings
{
    public ClockSettings Settings { get; set; } = new("Europe/Zurich", TimeSpan.FromHours(14), CompanyActive: true);

    public Task<ClockSettings?> GetAsync(TenantId company, CancellationToken cancellationToken) => Task.FromResult<ClockSettings?>(Settings);
}
