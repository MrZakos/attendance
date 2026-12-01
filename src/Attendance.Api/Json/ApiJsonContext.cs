using System.Text.Json;
using System.Text.Json.Serialization;
using Attendance.Api.Employees;

namespace Attendance.Api.Json;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AddEmployeeRequest))]
[JsonSerializable(typeof(EmployeeAddedResponse))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
