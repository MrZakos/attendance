using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.AddEmployee;

public sealed record AddEmployeeCommand(TenantId Company, UserId Admin, string? PersonnelNumber, string? DisplayName, string? LocalName, Guid? TeamId = null);
