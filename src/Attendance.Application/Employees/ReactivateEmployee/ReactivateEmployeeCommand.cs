using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ReactivateEmployee;

public sealed record ReactivateEmployeeCommand(TenantId Company, UserId Admin, EmployeeId Employee);
