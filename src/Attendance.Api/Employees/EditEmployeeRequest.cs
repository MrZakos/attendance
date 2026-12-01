using System.Text.Json.Serialization;

namespace Attendance.Api.Employees;

public sealed record EditEmployeeRequest(string? DisplayName, [property: JsonRequired] Guid? TeamId);
