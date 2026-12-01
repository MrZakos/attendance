using Attendance.Domain.Identity;

namespace Attendance.Application.Company.GetSettings;

public sealed record GetCompanySettingsQuery(TenantId Company);
