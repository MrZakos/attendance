using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.AddShift;

public sealed record AddShiftCommand(
    TenantId Company,
    UserId Actor,
    bool ActsAsAdmin,
    Guid IdempotencyKey,
    EmployeeId Employee,
    ManualTime Start,
    ManualTime End,
    string? Reason);
