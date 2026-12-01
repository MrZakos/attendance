namespace Attendance.Application.Employees;

public sealed record EmployeePage(IReadOnlyList<EmployeeView> Items, string? Next);
