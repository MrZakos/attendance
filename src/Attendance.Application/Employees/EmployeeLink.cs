using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeeLink(EmployeeId Employee, UserId User, TeamId? Team);
