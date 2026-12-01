namespace Attendance.Application.Employees.ImportEmployees;

public sealed record EmployeesImported(IReadOnlyList<ImportedRow> Rows) : EmployeeImportResult;
