using Attendance.Domain.Employees;

namespace Attendance.Api.Employees;

public sealed record EmployeeResponse(
    Guid Id,
    string PersonnelNumber,
    string DisplayName,
    string SignInName,
    Guid? TeamId,
    EmployeeStatus Status,
    bool Activated,
    bool AccountActive,
    string Version);
