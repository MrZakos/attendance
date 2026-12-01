using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking.GetStatus;

public sealed record GetStatusQuery(TenantId Company, UserId User);
