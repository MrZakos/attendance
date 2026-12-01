using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.GetEmployee;

public sealed record GetEmployeeQuery(TenantId Company, EmployeeId Employee);
