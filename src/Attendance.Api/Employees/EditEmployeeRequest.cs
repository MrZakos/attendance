namespace Attendance.Api.Employees;

public sealed record EditEmployeeRequest(string? DisplayName, Guid? TeamId = null);
