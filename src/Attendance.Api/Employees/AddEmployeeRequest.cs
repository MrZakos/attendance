namespace Attendance.Api.Employees;

public sealed record AddEmployeeRequest(string? PersonnelNumber, string? DisplayName, string? LocalName, Guid? TeamId = null);
