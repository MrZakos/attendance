using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ResetEmployeePassword;

public sealed record ResetEmployeePasswordCommand(TenantId Company, UserId Admin, EmployeeId Employee);
