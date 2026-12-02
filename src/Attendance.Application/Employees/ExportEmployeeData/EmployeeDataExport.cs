using Attendance.Application.Accounts;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Teams;

namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed record EmployeeDataExport(
    DateTimeOffset ExportedAt,
    DateOnly ExportedOn,
    string TimeZoneId,
    EmployeeView Employee,
    TeamView? Team,
    IReadOnlyList<TeamView> ManagedTeams,
    AccountExport? Account,
    IReadOnlyList<ShiftHistoryView> Shifts,
    IReadOnlyList<ExportedAuditEvent> AuditEvents);
