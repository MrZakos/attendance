using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking.ClockOut;

public sealed record ClockOutCommand(TenantId Company, UserId User, Guid IdempotencyKey);
