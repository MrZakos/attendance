using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.VoidShift;

public sealed record VoidShiftCommand(
    TenantId Company,
    UserId Actor,
    bool ActsAsAdmin,
    Guid IdempotencyKey,
    ShiftId Shift,
    string? Reason,
    string ExpectedVersion);
