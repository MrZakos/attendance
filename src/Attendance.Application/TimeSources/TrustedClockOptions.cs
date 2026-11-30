namespace Attendance.Application.TimeSources;

public sealed class TrustedClockOptions
{
    public const string SectionName = "TrustedClock";

    public TimeSpan MaxServerSkew { get; set; } = TimeSpan.FromMinutes(2);

    public TimeSpan ProviderAgreement { get; set; } = TimeSpan.FromSeconds(5);

    public int FailuresBeforeRest { get; set; } = 3;

    public TimeSpan RestPeriod { get; set; } = TimeSpan.FromSeconds(30);
}
