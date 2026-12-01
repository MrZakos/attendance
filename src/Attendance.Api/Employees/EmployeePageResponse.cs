namespace Attendance.Api.Employees;

public sealed record EmployeePageResponse(EmployeeResponse[] Items, string? Next);
