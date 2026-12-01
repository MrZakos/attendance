using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ImportEmployees;

public sealed record ImportEmployeesCommand(TenantId Company, UserId Admin, string? Csv);
