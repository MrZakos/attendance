namespace Attendance.Application.Employees.ImportEmployees;

public sealed record EmployeeCsvMalformed(int Line, string Code) : EmployeeCsvResult;
