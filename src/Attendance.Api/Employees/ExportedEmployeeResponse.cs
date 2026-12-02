using Attendance.Domain.Employees;

namespace Attendance.Api.Employees;

public sealed record ExportedEmployeeResponse(
    Guid Id,
    string PersonnelNumber,
    string DisplayName,
    string SignInName,
    EmployeeStatus Status,
    bool Activated,
    bool AccountActive,
    ExportedTeamResponse? Team);
