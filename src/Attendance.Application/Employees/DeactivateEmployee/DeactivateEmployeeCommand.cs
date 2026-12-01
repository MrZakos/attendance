using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.DeactivateEmployee;

public sealed record DeactivateEmployeeCommand(TenantId Company, UserId Admin, EmployeeId Employee);
