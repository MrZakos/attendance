namespace Attendance.Application.Employees.ImportEmployees;

public sealed record EmployeeCsvRow(int Line, IReadOnlyList<string> Fields);
