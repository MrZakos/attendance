using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed record ShiftClosed(ShiftId ShiftId, TimeSpan Duration) : CloseShiftResult;
