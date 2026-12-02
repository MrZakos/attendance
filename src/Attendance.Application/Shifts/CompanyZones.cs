using Attendance.Application.Clocking;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public static class CompanyZones
{
    public static async Task<string> OfAsync(IClockSettings settings, TenantId company, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return (await settings.GetAsync(company, cancellationToken) ?? throw new InvalidOperationException("The company of the session has no settings.")).TimeZoneId;
    }
}
