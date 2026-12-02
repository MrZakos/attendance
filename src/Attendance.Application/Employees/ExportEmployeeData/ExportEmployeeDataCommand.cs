using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed record ExportEmployeeDataCommand(TenantId Company, UserId Admin, EmployeeId Employee);
