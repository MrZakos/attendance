using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ListEmployees;

public sealed record ListEmployeesQuery(TenantId Company, Guid? TeamId, EmployeeStatus? Status, string? After, int? Limit);
