using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking.ClockIn;

public sealed record ClockInCommand(TenantId Company, UserId User, Guid IdempotencyKey);
