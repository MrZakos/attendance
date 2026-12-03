using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public sealed record ReachableEmployee(EmployeeId Employee, UserId User, string PersonnelNumber, TeamId? Team, bool Active);
