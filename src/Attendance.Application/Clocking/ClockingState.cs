using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking;

public sealed record ClockingState(EmployeeId Employee, bool CanClock, Shift? Shift);
