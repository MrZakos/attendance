using Attendance.Domain.Tenants;

namespace Attendance.Api.Platform;

public sealed record CompanyListItemResponse(Guid Id, string Code, string Name, TenantStatus Status, string TimeZoneId);
