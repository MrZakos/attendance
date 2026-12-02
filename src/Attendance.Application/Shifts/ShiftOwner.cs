using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ShiftOwner(EmployeeId Employee, UserId User, TeamId? Team);
