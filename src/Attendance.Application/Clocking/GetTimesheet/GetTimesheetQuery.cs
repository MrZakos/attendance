using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking.GetTimesheet;

public sealed record GetTimesheetQuery(TenantId Company, UserId User, DateOnly From, DateOnly To);
