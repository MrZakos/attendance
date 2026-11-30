using Attendance.Domain.Identity;
using NodaTime;

namespace Attendance.Domain.Tenants;

public sealed class Tenant
{
    public Tenant(TenantId id, string name, string timeZoneId, TenantSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(settings);
        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId) is null)
        {
            throw new ArgumentException($"'{timeZoneId}' is not an IANA time zone.", nameof(timeZoneId));
        }

        Id = id;
        Name = name;
        TimeZoneId = timeZoneId;
        Settings = settings;
        Status = TenantStatus.Active;
    }

    private Tenant()
    {
        Name = string.Empty;
        TimeZoneId = string.Empty;
        Settings = TenantSettings.Default;
    }

    public TenantId Id { get; }

    public string Name { get; private set; }

    public string TimeZoneId { get; }

    public TenantStatus Status { get; private set; }

    public TenantSettings Settings { get; private set; }

    public DateTimeZone TimeZone => DateTimeZoneProviders.Tzdb[TimeZoneId];
}
