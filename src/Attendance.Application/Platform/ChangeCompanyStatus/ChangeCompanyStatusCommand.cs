using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Platform.ChangeCompanyStatus;

public sealed record ChangeCompanyStatusCommand(TenantId Company, TenantStatus Status, UserId Operator);
