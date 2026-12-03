using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Companies;

public sealed record CompanyListing(TenantId Id, string Code, string Name, TenantStatus Status, string TimeZoneId);
