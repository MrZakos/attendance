namespace Attendance.Api.Company;

public sealed record UpdateSettingsRequest(double? MissingClockOutLimitHours = null, int? RetentionYears = null, bool? RequireEmployeeMfa = null);
