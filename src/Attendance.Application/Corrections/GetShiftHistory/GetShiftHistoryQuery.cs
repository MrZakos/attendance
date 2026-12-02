using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record GetShiftHistoryQuery(TenantId Company, UserId Actor, bool ActsAsAdmin, ShiftId Shift);
