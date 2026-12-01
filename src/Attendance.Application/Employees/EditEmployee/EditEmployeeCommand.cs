using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.EditEmployee;

public sealed record EditEmployeeCommand(TenantId Company, UserId Admin, EmployeeId Employee, string? DisplayName, Guid? TeamId, string? ExpectedVersion);
