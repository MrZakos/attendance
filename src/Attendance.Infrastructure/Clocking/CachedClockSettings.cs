using System.Globalization;
using Attendance.Application.Clocking;
using Attendance.Application.Companies;
using Attendance.Domain.Identity;
using Microsoft.Extensions.Caching.Hybrid;

namespace Attendance.Infrastructure.Clocking;

internal sealed class CachedClockSettings(HybridCache cache, ICompanyRegistry companies) : IClockSettings
{
    private static readonly HybridCacheEntryOptions Entry = new()
    {
        Expiration = TimeSpan.FromSeconds(60),
        LocalCacheExpiration = TimeSpan.FromSeconds(60),
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };

    public static string Key(TenantId company) => string.Create(CultureInfo.InvariantCulture, $"clock-settings:{company.Value:N}");

    public async Task<ClockSettings?> GetAsync(TenantId company, CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync<(TenantId Company, ICompanyRegistry Companies), ClockSettings?>(
            Key(company),
            (company, companies),
            static async (state, token) => await state.Companies.FindAsync(state.Company, token) is { } record
                ? new ClockSettings(record.Company.TimeZoneId, record.Company.Settings.MissingClockOutLimit, record.Company.IsActive)
                : null,
            Entry,
            cancellationToken: cancellationToken);
}
