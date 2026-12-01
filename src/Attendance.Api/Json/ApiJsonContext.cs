using System.Text.Json;
using System.Text.Json.Serialization;
using Attendance.Api.Clocking;
using Attendance.Api.Company;
using Attendance.Api.Employees;
using Attendance.Api.Platform;

namespace Attendance.Api.Json;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, NumberHandling = JsonNumberHandling.Strict, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AddEmployeeRequest))]
[JsonSerializable(typeof(EmployeeAddedResponse))]
[JsonSerializable(typeof(ShiftResponse))]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(TimesheetResponse))]
[JsonSerializable(typeof(StoredProblem))]
[JsonSerializable(typeof(CreateCompanyRequest))]
[JsonSerializable(typeof(AddAdminRequest))]
[JsonSerializable(typeof(CompanyCreatedResponse))]
[JsonSerializable(typeof(CompanyAdminResponse))]
[JsonSerializable(typeof(CompanySettingsResponse))]
[JsonSerializable(typeof(UpdateSettingsRequest))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
