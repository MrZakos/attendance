using Attendance.Application.Employees.ImportEmployees;

namespace Attendance.Api.Employees;

public sealed record EmployeeImportRowResponse(
    int Line,
    string PersonnelNumber,
    string SignInName,
    ImportOutcome Result,
    Guid? EmployeeId,
    string? ActivationCode,
    DateTimeOffset? ActivationCodeExpiresAt,
    string? Problem);
