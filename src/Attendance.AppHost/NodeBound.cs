namespace Attendance.AppHost;

internal sealed record NodeBound(Version Lowest, int? BelowMajor)
{
    public bool Accepts(Version version) => version >= Lowest && (BelowMajor is null || version.Major < BelowMajor);
}
