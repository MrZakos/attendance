using System.Text.Json.Serialization;

namespace Attendance.Api.Employees;

public sealed record EditEmployeeRequest([property: JsonRequired] string? DisplayName, [property: JsonRequired] Guid? TeamId);
