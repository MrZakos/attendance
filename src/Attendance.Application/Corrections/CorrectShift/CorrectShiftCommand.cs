using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.CorrectShift;

public sealed record CorrectShiftCommand(
    TenantId Company,
    UserId Actor,
    bool ActsAsAdmin,
    Guid IdempotencyKey,
    ShiftId Shift,
    ManualTime? Start,
    ManualTime? End,
    string? Reason,
    string ExpectedVersion);
