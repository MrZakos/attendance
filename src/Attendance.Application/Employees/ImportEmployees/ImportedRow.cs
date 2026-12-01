using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ImportEmployees;

public sealed record ImportedRow(
    int Line,
    string PersonnelNumber,
    string SignInName,
    ImportOutcome Outcome,
    EmployeeId? Employee,
    IssuedActivationCode? ActivationCode,
    string? Problem);
