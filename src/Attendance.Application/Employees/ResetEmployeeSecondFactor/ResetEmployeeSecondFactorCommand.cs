using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ResetEmployeeSecondFactor;

public sealed record ResetEmployeeSecondFactorCommand(TenantId Company, UserId Admin, EmployeeId Employee);
