using System.Text.Json;
using System.Text.Json.Serialization;
using Attendance.Api.Audit;
using Attendance.Api.Clocking;
using Attendance.Api.Company;
using Attendance.Api.Employees;
using Attendance.Api.Payroll;
using Attendance.Api.Platform;
using Attendance.Api.Shifts;
using Attendance.Api.Teams;

namespace Attendance.Api.Json;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, NumberHandling = JsonNumberHandling.Strict, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AddEmployeeRequest))]
[JsonSerializable(typeof(EmployeeAddedResponse))]
[JsonSerializable(typeof(ActivationCodeResponse))]
[JsonSerializable(typeof(EmployeeImportResponse))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(ShiftResponse))]
[JsonSerializable(typeof(StatusResponse))]
[JsonSerializable(typeof(TimesheetResponse))]
[JsonSerializable(typeof(StoredProblem))]
[JsonSerializable(typeof(CreateCompanyRequest))]
[JsonSerializable(typeof(AddAdminRequest))]
[JsonSerializable(typeof(CompanyCreatedResponse))]
[JsonSerializable(typeof(CompanyListItemResponse[]))]
[JsonSerializable(typeof(CompanyAdminResponse))]
[JsonSerializable(typeof(CompanySettingsResponse))]
[JsonSerializable(typeof(UpdateSettingsRequest))]
[JsonSerializable(typeof(TeamResponse))]
[JsonSerializable(typeof(EmployeeResponse))]
[JsonSerializable(typeof(EmployeePageResponse))]
[JsonSerializable(typeof(EmployeeDataExportResponse))]
[JsonSerializable(typeof(EditEmployeeRequest))]
[JsonSerializable(typeof(TeamResponse[]))]
[JsonSerializable(typeof(CreateTeamRequest))]
[JsonSerializable(typeof(RenameTeamRequest))]
[JsonSerializable(typeof(TeamManagersRequest))]
[JsonSerializable(typeof(ManualShiftRequest))]
[JsonSerializable(typeof(ShiftCorrectionRequest))]
[JsonSerializable(typeof(ShiftVoidRequest))]
[JsonSerializable(typeof(ShiftHistoryResponse))]
[JsonSerializable(typeof(ShiftPageResponse))]
[JsonSerializable(typeof(PresenceResponse))]
[JsonSerializable(typeof(PeopleResponse))]
[JsonSerializable(typeof(AuditPageResponse))]
[JsonSerializable(typeof(PayrollMonthResponse))]
[JsonSerializable(typeof(PayrollMonthResponse[]))]
[JsonSerializable(typeof(ReopenMonthRequest))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
