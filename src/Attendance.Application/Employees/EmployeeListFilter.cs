using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeeListFilter(TeamId? Team, EmployeeStatus? Status, string? After, int Limit);
