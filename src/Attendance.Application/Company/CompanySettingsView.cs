namespace Attendance.Application.Company;

public sealed record CompanySettingsView(TimeSpan MissingClockOutLimit, int RetentionYears, bool RequireEmployeeMfa, string Version);
