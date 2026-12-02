using Attendance.Api.Shifts;

namespace Attendance.Api.Employees;

public sealed record EmployeeDataExportResponse(
    DateTimeOffset ExportedAt,
    string TimeZone,
    ExportedEmployeeResponse Employee,
    ExportedTeamResponse[] ManagedTeams,
    ExportedAccountResponse? Account,
    ShiftHistoryResponse[] Shifts,
    ExportedAuditEventResponse[] AuditEvents);
