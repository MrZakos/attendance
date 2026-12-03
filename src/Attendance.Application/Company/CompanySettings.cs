using Attendance.Application.Companies;

namespace Attendance.Application.Company;

public static class CompanySettings
{
    public const double ShortestMissingClockOutLimitHours = 1;
    public const double LongestMissingClockOutLimitHours = 24;
    public const int LongestRetentionYears = 30;

    public static CompanySettingsView View(CompanyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var settings = record.Company.Settings;
        return new CompanySettingsView(settings.MissingClockOutLimit, settings.RetentionYears, settings.RequireEmployeeMfa, record.Version);
    }
}
