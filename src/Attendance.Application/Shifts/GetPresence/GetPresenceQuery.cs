using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.GetPresence;

public sealed record GetPresenceQuery(TenantId Company, UserId Actor, bool ActsAsAdmin, Guid? TeamId);
