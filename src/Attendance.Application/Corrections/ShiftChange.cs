using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections;

public sealed record ShiftChange(
    int Status,
    Shift Shift,
    string TimeZoneId,
    ShiftCorrectionKind Kind,
    string? Before,
    string Reason,
    UserId Actor,
    string Action);
