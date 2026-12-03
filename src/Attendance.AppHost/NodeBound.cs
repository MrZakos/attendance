namespace Attendance.AppHost;

internal sealed record NodeBound(Version Lowest, int? BelowMajor)
{
    public bool Accepts(Version version, bool preRelease) =>
        (version > Lowest || (version == Lowest && !preRelease)) && (BelowMajor is null || version.Major < BelowMajor);
}
