namespace Attendance.Application.Employees.ImportEmployees;

public sealed record EmployeeCsvParsed(IReadOnlyList<EmployeeCsvRow> Rows) : EmployeeCsvResult;
