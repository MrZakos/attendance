using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using NodaTime;

namespace Attendance.Domain.Tenants;

public sealed class Tenant
{
    public Tenant(TenantId id, string name, string code, string timeZoneId, TenantSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(settings);
        if (!IsUsableCode(code))
        {
            throw new ArgumentException($"'{code}' is not a usable company code.", nameof(code));
        }

        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId) is null)
        {
            throw new ArgumentException($"'{timeZoneId}' is not an IANA time zone.", nameof(timeZoneId));
        }

        Id = id;
        Name = name;
        Code = code;
        TimeZoneId = timeZoneId;
        Settings = settings;
        Status = TenantStatus.Active;
    }

    private Tenant()
    {
        Name = string.Empty;
        Code = string.Empty;
        TimeZoneId = string.Empty;
        Settings = TenantSettings.Default;
    }

    public TenantId Id { get; }

    public string Name { get; private set; }

    public string Code { get; }

    public string TimeZoneId { get; }

    public TenantStatus Status { get; private set; }

    public TenantSettings Settings { get; private set; }

    public bool IsActive => Status == TenantStatus.Active;

    public DateTimeZone TimeZone => DateTimeZoneProviders.Tzdb[TimeZoneId];

    public static bool IsUsableCode(string? code) =>
        SignInName.IsValidCompanyCode(code) && !string.Equals(code, SignInName.PlatformCompanyCode, StringComparison.Ordinal);

    public void Suspend() => Status = TenantStatus.Suspended;

    public void Resume() => Status = TenantStatus.Active;

    public void ChangeSettings(TenantSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Settings = settings;
    }
}
