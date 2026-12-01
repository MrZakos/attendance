namespace Attendance.Application.Employees.ImportEmployees;

public sealed record EmployeeImportRejected(IReadOnlyList<ImportProblem> Problems, IReadOnlyList<string> UnknownTeams) : EmployeeImportResult;
