using Attendance.Domain.Tenants;

namespace Attendance.Application.Companies;

public sealed record CompanyRecord(Tenant Company, string Version);
