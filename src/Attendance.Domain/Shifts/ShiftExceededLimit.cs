using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed record ShiftExceededLimit(ShiftId ShiftId, TimeSpan Elapsed, TimeSpan Limit) : CloseShiftResult;
