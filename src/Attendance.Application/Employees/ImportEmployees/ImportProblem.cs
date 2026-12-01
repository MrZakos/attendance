namespace Attendance.Application.Employees.ImportEmployees;

public sealed record ImportProblem(int Line, string Field, string Code);
