using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeeRecord(EmployeeId Id, UserId User, string PersonnelNumber, TeamId? Team, EmployeeStatus Status, string Version);
