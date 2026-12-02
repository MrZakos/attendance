using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed record ShiftAlreadyVoided(ShiftId ShiftId) : ShiftEditResult;
