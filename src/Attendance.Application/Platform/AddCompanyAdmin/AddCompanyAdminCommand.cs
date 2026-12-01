using Attendance.Domain.Identity;

namespace Attendance.Application.Platform.AddCompanyAdmin;

public sealed record AddCompanyAdminCommand(TenantId Company, string LocalName, string DisplayName, UserId Operator);
