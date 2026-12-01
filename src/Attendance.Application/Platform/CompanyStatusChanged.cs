using Attendance.Domain.Tenants;

namespace Attendance.Application.Platform;

public sealed record CompanyStatusChanged(TenantStatus Status) : PlatformResult;
