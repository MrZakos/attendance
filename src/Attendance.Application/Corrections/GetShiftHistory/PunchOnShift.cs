using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record PunchOnShift(ShiftId Shift, PunchView Punch);
