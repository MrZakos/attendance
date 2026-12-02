using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.ListShifts;

public sealed record ListShiftsQuery(
    TenantId Company,
    UserId Actor,
    bool ActsAsAdmin,
    Guid? EmployeeId,
    Guid? TeamId,
    DateOnly From,
    DateOnly To,
    ShiftMark? Mark,
    string? After,
    int? Limit);
