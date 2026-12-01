using Attendance.Domain.Identity;

namespace Attendance.Application.Company.UpdateSettings;

public sealed record UpdateCompanySettingsCommand(
    TenantId Company,
    string ExpectedVersion,
    TimeSpan? MissingClockOutLimit,
    int? RetentionYears,
    bool? RequireEmployeeMfa,
    UserId Actor);
