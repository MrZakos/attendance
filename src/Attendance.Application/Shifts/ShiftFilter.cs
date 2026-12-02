using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ShiftFilter(EmployeeId? Employee, TeamId? Team, DateOnly From, DateOnly To, ShiftMark? Mark, ShiftCursor? After, int Take);
