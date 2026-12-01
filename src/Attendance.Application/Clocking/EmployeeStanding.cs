using Attendance.Domain.Identity;

namespace Attendance.Application.Clocking;

public sealed record EmployeeStanding(EmployeeId Employee, bool CanClock);
