using Attendance.Domain.Identity;

namespace Attendance.Application.Platform;

public sealed record CompanyCreated(TenantId Company) : PlatformResult;
