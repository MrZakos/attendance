using System.Globalization;
using System.Text.Json;
using Attendance.Api.Json;
using Attendance.Api.Shifts;
using Attendance.Application.Accounts;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Application.Teams;

namespace Attendance.Api.Employees;

public static class DataExportViews
{
    public const string MediaType = "application/json";

    public static EmployeeDataExportResponse Response(EmployeeDataExport export)
    {
        ArgumentNullException.ThrowIfNull(export);

        var employee = export.Employee;
        return new EmployeeDataExportResponse(
            export.ExportedAt,
            export.TimeZoneId,
            new ExportedEmployeeResponse(
                employee.Id.Value,
                employee.PersonnelNumber,
                employee.DisplayName,
                employee.SignInName,
                employee.Status,
                employee.Activated,
                employee.AccountActive,
                export.Team is { } team ? Team(team) : null),
            [.. export.ManagedTeams.Select(Team)],
            export.Account is { } account ? Account(account) : null,
            [.. export.Shifts.Select(ShiftHistoryViews.Response)],
            [.. export.AuditEvents.Select(entry => new ExportedAuditEventResponse(
                entry.At,
                entry.Action,
                entry.Actor,
                entry.Entity,
                entry.Data is { } data ? JsonElements.Parse(data) : null))]);
    }

    public static byte[] Json(EmployeeDataExport export) => JsonSerializer.SerializeToUtf8Bytes(Response(export), ApiJsonContext.Default.EmployeeDataExportResponse);

    public static string FileName(string personnelNumber, DateOnly exportedOn)
    {
        ArgumentNullException.ThrowIfNull(personnelNumber);

        return string.Create(CultureInfo.InvariantCulture, $"employee-data-{personnelNumber.Replace('/', '_')}-{exportedOn:yyyy-MM-dd}.json");
    }

    private static ExportedTeamResponse Team(TeamView team) => new(team.Id.Value, team.Name);

    private static ExportedAccountResponse Account(AccountExport account) =>
        new(
            [.. account.Roles],
            account.TwoStepSignIn,
            account.HasAuthenticator,
            account.RecoveryCodesLeft,
            account.LockedOutUntil,
            account.FailedSignIns,
            [.. account.Passkeys.Select(passkey => new ExportedPasskeyResponse(passkey.Name, passkey.CreatedAt))],
            [.. account.Sessions.Select(session => new ExportedSessionResponse(session.SignedInAt, session.ExpiresAt))],
            [.. account.ActivationCodes.Select(code => new ExportedActivationCodeResponse(code.CreatedAt, code.ExpiresAt, code.UsedAt, code.RevokedAt))]);
}
