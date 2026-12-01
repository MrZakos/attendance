namespace Attendance.Domain.Tenants;

public sealed record TenantSettings
{
    public const int MinimumRetentionYears = 5;

    public TenantSettings(TimeSpan missingClockOutLimit, int retentionYears, bool requireEmployeeMfa)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(missingClockOutLimit, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(retentionYears, MinimumRetentionYears);

        MissingClockOutLimit = missingClockOutLimit;
        RetentionYears = retentionYears;
        RequireEmployeeMfa = requireEmployeeMfa;
    }

    public static TenantSettings Default { get; } = new(TimeSpan.FromHours(14), MinimumRetentionYears, requireEmployeeMfa: false);

    public TimeSpan MissingClockOutLimit { get; }

    public int RetentionYears { get; }

    public bool RequireEmployeeMfa { get; }
}
