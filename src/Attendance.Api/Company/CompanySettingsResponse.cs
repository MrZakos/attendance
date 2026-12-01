namespace Attendance.Api.Company;

public sealed record CompanySettingsResponse(double MissingClockOutLimitHours, int RetentionYears, bool RequireEmployeeMfa);
