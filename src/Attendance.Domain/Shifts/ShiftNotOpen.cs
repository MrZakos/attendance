using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed record ShiftNotOpen(ShiftId ShiftId, ShiftStatus Status) : CloseShiftResult;
