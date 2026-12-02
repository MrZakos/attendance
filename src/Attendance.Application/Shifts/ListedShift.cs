using Attendance.Application.Clocking;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ListedShift(ShiftView Shift, EmployeeId Employee, UserId User, string PersonnelNumber, TeamId? Team);
