namespace Attendance.Application.Company.UpdateSettings;

public sealed record CompanySettingsUpdated(CompanySettingsView Settings) : UpdateSettingsResult;
